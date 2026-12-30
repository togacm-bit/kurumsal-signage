import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const signalr = vi.hoisted(() => ({
  handlers: new Map<string, (...args: unknown[]) => void>(),
  onclose: null as ((error?: Error) => void) | null,
  reconnected: null as (() => void) | null,
  start: vi.fn(async () => {}),
  stop: vi.fn(async () => {
    signalr.onclose?.();
  }),
  state: 'Disconnected',
  url: ''
}));

vi.mock('@microsoft/signalr', () => {
  class HubConnectionBuilder {
    withUrl(url: string) {
      signalr.url = url;
      return this;
    }

    withAutomaticReconnect() {
      return this;
    }

    configureLogging() {
      return this;
    }

    build() {
      return {
        get state() {
          return signalr.state;
        },
        on(name: string, handler: (...args: unknown[]) => void) {
          signalr.handlers.set(name, handler);
        },
        onclose(callback: (error?: Error) => void) {
          signalr.onclose = callback;
        },
        onreconnected(callback: () => void) {
          signalr.reconnected = callback;
        },
        async start() {
          await signalr.start();
          signalr.state = 'Connected';
        },
        async stop() {
          signalr.state = 'Disconnected';
          await signalr.stop();
        }
      };
    }
  }

  return {
    HubConnectionBuilder,
    HubConnectionState: {
      Disconnected: 'Disconnected',
      Connecting: 'Connecting',
      Connected: 'Connected',
      Disconnecting: 'Disconnecting',
      Reconnecting: 'Reconnecting'
    },
    LogLevel: { Warning: 0 }
  };
});

import { createTrainingConnection } from './trainingHub';

function makeHandlers() {
  return {
    onSessionChanged: vi.fn(),
    onParticipantsChanged: vi.fn(),
    onReconnected: vi.fn(),
    onDisconnected: vi.fn(),
    onMediaChanged: vi.fn()
  };
}

describe('createTrainingConnection', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    signalr.handlers.clear();
    signalr.onclose = null;
    signalr.reconnected = null;
    signalr.start = vi.fn(async () => {});
    signalr.stop = vi.fn(async () => {
      signalr.onclose?.();
    });
    signalr.state = 'Disconnected';
    signalr.url = '';
  });

  afterEach(() => {
    vi.clearAllTimers();
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('retries after initial start failure and resyncs once connected', async () => {
    signalr.start = vi
      .fn<() => Promise<void>>()
      .mockRejectedValueOnce(new Error('hub down'))
      .mockResolvedValue(undefined);
    const handlers = makeHandlers();

    const connection = createTrainingConnection(handlers);
    await connection.start();

    expect(handlers.onDisconnected).toHaveBeenCalledTimes(1);
    expect(handlers.onReconnected).not.toHaveBeenCalled();
    expect(signalr.start).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(29_999);
    expect(signalr.start).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(1);
    expect(signalr.start).toHaveBeenCalledTimes(2);
    expect(handlers.onReconnected).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(90_000);
    expect(signalr.start).toHaveBeenCalledTimes(2);
  });

  it('retries after connection close and resyncs once connected', async () => {
    const handlers = makeHandlers();

    const connection = createTrainingConnection(handlers);
    await connection.start();
    expect(handlers.onDisconnected).not.toHaveBeenCalled();

    signalr.state = 'Disconnected';
    signalr.onclose?.(new Error('reconnect exhausted'));

    expect(handlers.onDisconnected).toHaveBeenCalledTimes(1);
    expect(signalr.start).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(30_000);
    expect(signalr.start).toHaveBeenCalledTimes(2);
    expect(handlers.onReconnected).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(60_000);
    expect(signalr.start).toHaveBeenCalledTimes(2);
  });

  it('stop cancels pending retries and ignores stop-initiated close', async () => {
    signalr.start = vi
      .fn<() => Promise<void>>()
      .mockRejectedValueOnce(new Error('hub down'))
      .mockResolvedValue(undefined);
    const failedHandlers = makeHandlers();

    const failedConnection = createTrainingConnection(failedHandlers);
    await failedConnection.start();
    expect(failedHandlers.onDisconnected).toHaveBeenCalledTimes(1);

    await failedConnection.stop();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(signalr.start).toHaveBeenCalledTimes(1);

    signalr.start = vi.fn(async () => {});
    const connectedHandlers = makeHandlers();
    const connectedConnection = createTrainingConnection(connectedHandlers);
    await connectedConnection.start();

    await connectedConnection.stop();
    expect(connectedHandlers.onDisconnected).not.toHaveBeenCalled();

    const startsAfterStop = signalr.start.mock.calls.length;
    await vi.advanceTimersByTimeAsync(60_000);
    expect(signalr.start).toHaveBeenCalledTimes(startsAfterStop);
  });

  it('keeps event routing and does not retry when start succeeds', async () => {
    const handlers = makeHandlers();

    const connection = createTrainingConnection(handlers);
    await connection.start();

    expect(signalr.url).toBe('/hubs/training');
    expect(handlers.onDisconnected).not.toHaveBeenCalled();

    await vi.advanceTimersByTimeAsync(60_000);
    expect(signalr.start).toHaveBeenCalledTimes(1);

    signalr.handlers.get('SessionChanged')?.(null);
    expect(handlers.onSessionChanged).toHaveBeenCalledWith(null);

    signalr.handlers.get('ParticipantsChanged')?.(undefined);
    expect(handlers.onParticipantsChanged).toHaveBeenCalledWith([]);

    signalr.reconnected?.();
    expect(handlers.onReconnected).toHaveBeenCalledTimes(1);

    await connection.stop();
  });

  it('delivers MediaChanged and resyncs after reconnect', async () => {
    const handlers = makeHandlers();

    const connection = createTrainingConnection(handlers);
    await connection.start();

    signalr.handlers.get('MediaChanged')?.();
    expect(handlers.onMediaChanged).toHaveBeenCalledTimes(1);
    expect(handlers.onSessionChanged).not.toHaveBeenCalled();

    signalr.state = 'Disconnected';
    signalr.onclose?.(new Error('network'));
    await vi.advanceTimersByTimeAsync(30_000);
    expect(handlers.onReconnected).toHaveBeenCalledTimes(1);

    signalr.handlers.get('MediaChanged')?.();
    expect(handlers.onMediaChanged).toHaveBeenCalledTimes(2);

    await connection.stop();
  });
});
