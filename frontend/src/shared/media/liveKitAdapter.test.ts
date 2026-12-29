import { beforeEach, describe, expect, it, vi } from 'vitest';

const lk = vi.hoisted(() => {
  const cameraTrack = { id: 'camera-track' } as unknown as MediaStreamTrack;
  const microphoneTrack = { id: 'microphone-track' } as unknown as MediaStreamTrack;
  return {
    cameraTrack,
    microphoneTrack,
    rooms: [] as MockRoom[],
    cameraError: null as Error | null
  };
});

interface MockRoom {
  url: string;
  token: string;
  handlers: Map<string, (...args: unknown[]) => void>;
  connect: ReturnType<typeof vi.fn>;
  disconnect: ReturnType<typeof vi.fn>;
  on: ReturnType<typeof vi.fn>;
  localParticipant: {
    setCameraEnabled: ReturnType<typeof vi.fn>;
    setMicrophoneEnabled: ReturnType<typeof vi.fn>;
  };
  emit(event: string, ...args: unknown[]): void;
}

vi.mock('livekit-client', () => {
  class Room implements MockRoom {
    url = '';
    token = '';
    handlers = new Map<string, (...args: unknown[]) => void>();
    connect = vi.fn(async (url: string, token: string) => {
      this.url = url;
      this.token = token;
    });
    disconnect = vi.fn(async () => {});
    on = vi.fn((event: string, handler: (...args: unknown[]) => void) => {
      this.handlers.set(event, handler);
    });
    localParticipant = {
      setCameraEnabled: vi.fn(async (enabled: boolean) => {
        if (!enabled) {
          return undefined;
        }
        if (lk.cameraError) {
          throw lk.cameraError;
        }
        return { track: { mediaStreamTrack: lk.cameraTrack } };
      }),
      setMicrophoneEnabled: vi.fn(async (enabled: boolean) =>
        enabled ? { track: { mediaStreamTrack: lk.microphoneTrack } } : undefined
      )
    };

    constructor() {
      lk.rooms.push(this);
    }

    emit(event: string, ...args: unknown[]) {
      this.handlers.get(event)?.(...args);
    }
  }

  return {
    Room,
    RoomEvent: {
      TrackSubscribed: 'trackSubscribed',
      TrackUnsubscribed: 'trackUnsubscribed',
      Reconnecting: 'reconnecting',
      Reconnected: 'reconnected',
      Disconnected: 'disconnected'
    }
  };
});

import { LiveKitMediaAdapter, type MediaAdapterError, type MediaLocalTrack } from './liveKitAdapter';

describe('LiveKitMediaAdapter', () => {
  beforeEach(() => {
    lk.rooms = [];
    lk.cameraError = null;
  });

  it('connects with server url and publish sources, cleans up', async () => {
    const requestToken = vi.fn(async () => ({
      url: 'wss://livekit.factory.local',
      room: 'training-session-1',
      token: 'token-1',
      expiresAtUtc: '2026-12-28T10:02:00Z'
    }));
    const onLocalTrack = vi.fn<(event: MediaLocalTrack) => void>();
    const onRemoteTrack = vi.fn();
    const onState = vi.fn();
    const adapter = new LiveKitMediaAdapter({
      requestToken,
      onLocalTrack,
      onRemoteTrack,
      onState
    });

    await adapter.open('main', { room: 'main', publishSources: ['camera'] });

    expect(requestToken).toHaveBeenCalledWith({ room: 'main', participantUserId: null });
    expect(lk.rooms).toHaveLength(1);
    const room = lk.rooms[0];
    expect(room.connect).toHaveBeenCalledWith('wss://livekit.factory.local', 'token-1');
    expect(room.localParticipant.setCameraEnabled).toHaveBeenCalledWith(true);
    expect(room.localParticipant.setMicrophoneEnabled).not.toHaveBeenCalled();
    expect(onLocalTrack).toHaveBeenCalledWith({
      key: 'main',
      kind: 'video',
      track: lk.cameraTrack
    });

    const remoteTrack = { id: 'remote-video' } as unknown as MediaStreamTrack;
    room.emit('trackSubscribed', { kind: 'video', mediaStreamTrack: remoteTrack }, {}, { identity: 'user-trainer' });
    expect(onRemoteTrack).toHaveBeenCalledWith({
      key: 'main',
      identity: 'user-trainer',
      kind: 'video',
      track: remoteTrack
    });

    await adapter.closeAll();
    expect(room.disconnect).toHaveBeenCalledWith(true);
    expect(onLocalTrack).toHaveBeenLastCalledWith({
      key: 'main',
      kind: 'video',
      track: null
    });
    expect(onState).toHaveBeenLastCalledWith({ key: 'main', status: 'disconnected' });
  });

  it('reconnects with fresh token after MediaChanged and restores tracks', async () => {
    const requestToken = vi
      .fn()
      .mockResolvedValueOnce({
        url: 'wss://livekit.factory.local',
        room: 'training-session-1',
        token: 'token-1',
        expiresAtUtc: '2026-12-28T10:02:00Z'
      })
      .mockResolvedValueOnce({
        url: 'wss://livekit.factory.local',
        room: 'training-session-1',
        token: 'token-2',
        expiresAtUtc: '2026-12-28T10:03:00Z'
      });
    const onLocalTrack = vi.fn();
    const adapter = new LiveKitMediaAdapter({ requestToken, onLocalTrack });

    await adapter.open('main', { room: 'main', publishSources: ['camera', 'microphone'] });
    expect(lk.rooms).toHaveLength(1);
    expect(lk.rooms[0].token).toBe('token-1');
    expect(lk.rooms[0].localParticipant.setCameraEnabled).toHaveBeenCalledWith(true);
    expect(lk.rooms[0].localParticipant.setMicrophoneEnabled).toHaveBeenCalledWith(true);
    onLocalTrack.mockClear();

    await adapter.refreshAll();

    expect(requestToken).toHaveBeenCalledTimes(2);
    expect(lk.rooms).toHaveLength(2);
    expect(lk.rooms[0].disconnect).toHaveBeenCalledWith(true);
    expect(lk.rooms[1].connect).toHaveBeenCalledWith('wss://livekit.factory.local', 'token-2');
    expect(lk.rooms[1].localParticipant.setCameraEnabled).toHaveBeenCalledWith(true);
    expect(lk.rooms[1].localParticipant.setMicrophoneEnabled).toHaveBeenCalledWith(true);
    expect(onLocalTrack).toHaveBeenCalledWith({
      key: 'main',
      kind: 'video',
      track: lk.cameraTrack
    });
    expect(onLocalTrack).toHaveBeenCalledWith({
      key: 'main',
      kind: 'audio',
      track: lk.microphoneTrack
    });
  });

  it('maps device permission errors and reports connection failures', async () => {
    lk.cameraError = new DOMException('denied', 'NotAllowedError');
    const requestToken = vi.fn(async () => ({
      url: 'wss://livekit.factory.local',
      room: 'training-session-1',
      token: 'token-1',
      expiresAtUtc: '2026-12-28T10:02:00Z'
    }));
    const errors: MediaAdapterError[] = [];
    const adapter = new LiveKitMediaAdapter({ requestToken, onError: (error) => errors.push(error) });

    await adapter.open('main', { room: 'main', publishSources: ['camera'] });
    expect(errors).toEqual([{ key: 'main', code: 'permission_denied', source: 'camera' }]);

    requestToken.mockRejectedValueOnce(new Error('offline'));
    await adapter.open('floor:user-1', { room: 'floor', participantUserId: 'user-1' });
    expect(errors).toContainEqual({ key: 'floor:user-1', code: 'connection_failed' });

    requestToken.mockRejectedValueOnce({ status: 409, code: 'floor_not_granted' });
    await adapter.open('floor:user-2', { room: 'floor', participantUserId: 'user-2' });
    expect(errors.filter((error) => error.key === 'floor:user-2')).toEqual([]);
  });

  it('reports state conflicts through onStateConflict without a connection error', async () => {
    const requestToken = vi
      .fn()
      .mockRejectedValueOnce({ status: 409, code: 'media_consent_required' })
      .mockRejectedValueOnce({ status: 409, code: 'media_channel_closed' })
      .mockRejectedValueOnce(new Error('offline'));
    const conflicts: string[] = [];
    const errors: MediaAdapterError[] = [];
    const states: Array<{ key: string; status: string }> = [];
    const adapter = new LiveKitMediaAdapter({
      requestToken,
      onStateConflict: (event) => conflicts.push(event.key),
      onError: (error) => errors.push(error),
      onState: (event) => states.push(event)
    });

    await adapter.open('floor', { room: 'floor' });
    await adapter.open('main', { room: 'main' });
    expect(conflicts).toEqual(['floor', 'main']);
    expect(errors).toEqual([]);
    expect(states.at(-1)).toEqual({ key: 'main', status: 'disconnected' });

    await adapter.open('floor', { room: 'floor' });
    expect(errors).toEqual([{ key: 'floor', code: 'connection_failed' }]);
  });
});
