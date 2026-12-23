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

import { createSignageAlertConnection } from './alertHub';

describe('createSignageAlertConnection', () => {
  beforeEach(() => {
    signalr.handlers.clear();
    signalr.reconnected = null;
    signalr.start = vi.fn(async () => {});
    signalr.stop = vi.fn(async () => {});
    signalr.state = 'Connected';
    signalr.url = '';
  });

  it('routes AlertChanged, contentless ScreenChanged and reconnect events', () => {
    const onAlertChanged = vi.fn();
    const onScreenChanged = vi.fn();
    const onReconnected = vi.fn();
    const connection = createSignageAlertConnection({
      onAlertChanged,
      onScreenChanged,
      onReconnected
    });

    expect(signalr.url).toBe('/hubs/signage');

    signalr.handlers.get('AlertChanged')?.(null);
    expect(onAlertChanged).toHaveBeenLastCalledWith(null);

    const alert = {
      level: 'Warning',
      title: 'Bakım',
      message: 'Hattında bakım var.',
      sentAtUtc: '2026-12-20T10:00:00Z',
      expiresAtUtc: '2026-12-20T10:01:00Z',
      remainingSeconds: 30
    };
    signalr.handlers.get('AlertChanged')?.(alert);
    expect(onAlertChanged).toHaveBeenLastCalledWith(alert);

    // Spec 0019 R-6: ScreenChanged içeriksiz gelir; handler yük almaz.
    signalr.handlers.get('ScreenChanged')?.();
    expect(onScreenChanged).toHaveBeenCalledTimes(1);
    expect(onScreenChanged).toHaveBeenCalledWith();

    signalr.reconnected?.();
    expect(onReconnected).toHaveBeenCalledTimes(1);
    expect(connection).toBeDefined();
  });

  it('leaves ScreenChanged optional and swallows start failures', async () => {
    const onAlertChanged = vi.fn();
    const connection = createSignageAlertConnection({ onAlertChanged });
    signalr.start = vi.fn(async () => {
      throw new Error('offline');
    });

    expect(() => signalr.handlers.get('ScreenChanged')?.()).not.toThrow();
    await expect(connection.start()).resolves.toBeUndefined();
    expect(signalr.start).toHaveBeenCalledTimes(1);
  });

  it('stop is a no-op when disconnected and swallows stop failures', async () => {
    const connection = createSignageAlertConnection({ onAlertChanged: vi.fn() });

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
