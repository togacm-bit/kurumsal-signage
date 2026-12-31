import { beforeEach, describe, expect, it, vi } from 'vitest';

const signalr = vi.hoisted(() => ({
  handlers: new Map<string, (...args: unknown[]) => void>(),
  reconnected: null as (() => void) | null,
  start: vi.fn(async () => {}),
  stop: vi.fn(async () => {}),
  state: 'Connected',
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
        onreconnected(callback: () => void) {
          signalr.reconnected = callback;
        },
        start: () => signalr.start(),
        stop: () => signalr.stop()
      };
    }
  }

  return {
    HubConnectionBuilder,
    HubConnectionState: { Disconnected: 'Disconnected', Connected: 'Connected' },
    LogLevel: { Warning: 0 }
  };
});

import { createQuizLiveConnection } from './quizLiveHub';

describe('createQuizLiveConnection', () => {
  beforeEach(() => {
    signalr.handlers.clear();
    signalr.reconnected = null;
    signalr.start = vi.fn(async () => {});
    signalr.stop = vi.fn(async () => {});
    signalr.state = 'Connected';
    signalr.url = '';
  });

  it('routes public, trainer, participant and reconnect events', () => {
    const onPublicStateChanged = vi.fn();
    const onTrainerStateChanged = vi.fn();
    const onParticipantStateChanged = vi.fn();
    const onReconnected = vi.fn();
    const connection = createQuizLiveConnection({
      onPublicStateChanged,
      onTrainerStateChanged,
      onParticipantStateChanged,
      onReconnected
    });

    expect(signalr.url).toBe('/hubs/quiz');

    // Sunucudan null gelen durum da null olarak iletilir; handler'lar opsiyoneldir.
    signalr.handlers.get('PublicStateChanged')?.(undefined);
    expect(onPublicStateChanged).toHaveBeenLastCalledWith(null);

    const publicState = { active: true };
    signalr.handlers.get('PublicStateChanged')?.(publicState);
    expect(onPublicStateChanged).toHaveBeenLastCalledWith(publicState);

    signalr.handlers.get('TrainerStateChanged')?.(null);
    expect(onTrainerStateChanged).toHaveBeenLastCalledWith(null);

    const participantState = { question: 'Soru' };
    signalr.handlers.get('ParticipantStateChanged')?.(participantState);
    expect(onParticipantStateChanged).toHaveBeenLastCalledWith(participantState);

    signalr.reconnected?.();
    expect(onReconnected).toHaveBeenCalledTimes(1);
    expect(connection).toBeDefined();
  });

  it('leaves handlers optional and swallows start failures', async () => {
    const connection = createQuizLiveConnection({});
    signalr.start = vi.fn(async () => {
      throw new Error('offline');
    });

    expect(() => signalr.handlers.get('PublicStateChanged')?.(null)).not.toThrow();
    expect(() => signalr.handlers.get('TrainerStateChanged')?.(null)).not.toThrow();
    expect(() => signalr.handlers.get('ParticipantStateChanged')?.(null)).not.toThrow();
    expect(() => signalr.reconnected?.()).not.toThrow();

    await expect(connection.start()).resolves.toBeUndefined();
    expect(signalr.start).toHaveBeenCalledTimes(1);
  });

  it('stop is a no-op when disconnected and swallows stop failures', async () => {
    const connection = createQuizLiveConnection({});

    signalr.state = 'Disconnected';
    await connection.stop();
    expect(signalr.stop).not.toHaveBeenCalled();

    signalr.state = 'Connected';
    signalr.stop = vi.fn(async () => {
      throw new Error('close failed');
    });
    await expect(connection.stop()).resolves.toBeUndefined();
    expect(signalr.stop).toHaveBeenCalledTimes(1);
  });
});
