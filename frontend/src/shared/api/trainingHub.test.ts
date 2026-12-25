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

import { createTrainingConnection } from './trainingHub';

describe('createTrainingConnection', () => {
  beforeEach(() => {
    signalr.handlers.clear();
    signalr.reconnected = null;
    signalr.start = vi.fn(async () => {});
    signalr.stop = vi.fn(async () => {});
    signalr.state = 'Connected';
    signalr.url = '';
  });

  it('routes session, participants and reconnect events with null/array fallbacks', () => {
    const onSessionChanged = vi.fn();
    const onParticipantsChanged = vi.fn();
    const onReconnected = vi.fn();
    const connection = createTrainingConnection({
      onSessionChanged,
      onParticipantsChanged,
      onReconnected
    });

    expect(signalr.url).toBe('/hubs/training');
    expect(connection).toBeDefined();

    const session = {
      id: 'session-1',
      title: 'İSG Temel',
      description: null,
      equipmentIds: [],
      startedAtUtc: '2026-12-20T10:00:00Z',
      presentationPosition: null,
      presentationTotal: null
    };
    signalr.handlers.get('SessionChanged')?.(session);
    expect(onSessionChanged).toHaveBeenLastCalledWith(session);
    signalr.handlers.get('SessionChanged')?.(null);
    expect(onSessionChanged).toHaveBeenLastCalledWith(null);

    const participants = [
      {
        displayName: 'Ayşe Yılmaz',
        joinedAtUtc: '2026-12-20T10:00:00Z',
        leftAtUtc: null,
        durationSeconds: null
      }
    ];
    signalr.handlers.get('ParticipantsChanged')?.(participants);
    expect(onParticipantsChanged).toHaveBeenLastCalledWith(participants);
    signalr.handlers.get('ParticipantsChanged')?.(undefined);
    expect(onParticipantsChanged).toHaveBeenLastCalledWith([]);

    signalr.reconnected?.();
    expect(onReconnected).toHaveBeenCalledTimes(1);
  });

  it('swallows start failures so the page falls back to REST', async () => {
    const connection = createTrainingConnection({
      onSessionChanged: vi.fn(),
      onParticipantsChanged: vi.fn()
    });
    signalr.start = vi.fn(async () => {
      throw new Error('offline');
    });

    await expect(connection.start()).resolves.toBeUndefined();
    expect(signalr.start).toHaveBeenCalledTimes(1);
  });

  it('stop is a no-op when disconnected and swallows stop failures', async () => {
    const connection = createTrainingConnection({
      onSessionChanged: vi.fn(),
      onParticipantsChanged: vi.fn()
    });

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
