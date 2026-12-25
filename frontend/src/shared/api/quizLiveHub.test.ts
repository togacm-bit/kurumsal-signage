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
    expect(connection).toBeDefined();

    const publicState = {
      sessionId: 'session-1',
      startedAtUtc: '2026-12-20T10:00:00Z',
      currentQuestion: null
    };
    signalr.handlers.get('PublicStateChanged')?.(publicState);
    expect(onPublicStateChanged).toHaveBeenLastCalledWith(publicState);
    signalr.handlers.get('PublicStateChanged')?.(null);
    expect(onPublicStateChanged).toHaveBeenLastCalledWith(null);

    const trainerState = {
      activeSessionId: 'session-1',
      activeStartedAtUtc: '2026-12-20T10:00:00Z',
      currentQuestion: null,
      lastEnded: null
    };
    signalr.handlers.get('TrainerStateChanged')?.(trainerState);
    expect(onTrainerStateChanged).toHaveBeenLastCalledWith(trainerState);

    const participantState = {
      activeSessionId: 'session-1',
      activeStartedAtUtc: '2026-12-20T10:00:00Z',
      hasJoined: true,
      currentQuestion: null,
      myAnswerOptionIndex: null,
      myAnswerCorrect: null,
      lastFinished: null
    };
    signalr.handlers.get('ParticipantStateChanged')?.(participantState);
    expect(onParticipantStateChanged).toHaveBeenLastCalledWith(participantState);

    signalr.reconnected?.();
    expect(onReconnected).toHaveBeenCalledTimes(1);
  });

  it('swallows start failures so the page falls back to REST', async () => {
    const connection = createQuizLiveConnection({});
    signalr.start = vi.fn(async () => {
      throw new Error('offline');
    });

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
