import { afterEach, describe, expect, it, vi } from 'vitest';

vi.mock('./liveKitAdapter', () => ({
  LiveKitMediaAdapter: class {
    options: unknown;
    constructor(options: unknown) {
      this.options = options;
    }
  }
}));

import { LiveKitMediaAdapter, type LiveKitMediaAdapterOptions } from './liveKitAdapter';
import { createMediaAdapter } from './mediaAdapter';
import type { VisualMediaPreset } from './visualMediaAdapter';

function baseOptions(): LiveKitMediaAdapterOptions {
  return {
    requestToken: vi.fn(async () => ({
      url: 'wss://visual.test',
      room: 'main',
      token: 'token',
      expiresAtUtc: '2026-12-29T10:00:00Z'
    }))
  };
}

function fakeTrack(kind: 'video' | 'audio') {
  return {
    id: `${kind}-track`,
    kind,
    stop: vi.fn()
  } as unknown as MediaStreamTrack;
}

function setPreset(preset: VisualMediaPreset | undefined) {
  if (preset === undefined) {
    delete (globalThis as { __KS_VISUAL_MEDIA__?: unknown }).__KS_VISUAL_MEDIA__;
  } else {
    (globalThis as { __KS_VISUAL_MEDIA__?: unknown }).__KS_VISUAL_MEDIA__ = preset;
  }
}

describe('createMediaAdapter', () => {
  afterEach(() => {
    setPreset(undefined);
    vi.restoreAllMocks();
  });

  it('creates the real adapter by default and the visual stub only with the harness flag', () => {
    const defaultAdapter = createMediaAdapter(baseOptions());
    expect(defaultAdapter).toBeInstanceOf(LiveKitMediaAdapter);

    setPreset({ local: { key: 'main', kinds: ['video'] } });
    const stub = createMediaAdapter(baseOptions());
    expect(stub).not.toBeInstanceOf(LiveKitMediaAdapter);
  });

  it('emits preset local and remote tracks, ignores device access and cleans up on close', async () => {
    setPreset({
      local: { key: 'main', kinds: ['video', 'audio'] },
      remote: [{ key: 'floor:user-ayse', kind: 'video' }]
    });
    const localTracks: Array<{ key: string; kind: string; track: unknown }> = [];
    const remoteTracks: Array<{ key: string; kind: string; track: unknown }> = [];
    const removed: Array<{ key: string; kind: string }> = [];
    const states: Array<{ key: string; status: string }> = [];
    const options: LiveKitMediaAdapterOptions = {
      ...baseOptions(),
      onLocalTrack: (event) => localTracks.push(event),
      onRemoteTrack: (event) => remoteTracks.push(event),
      onRemoteTrackRemoved: (event) => removed.push(event),
      onState: (event) => states.push(event)
    };
    const factory = vi.fn((kind: 'video' | 'audio') => fakeTrack(kind));
    const adapter = createMediaAdapter(options, factory);

    await adapter.open('main', { room: 'main', publishSources: [] });
    await adapter.open('floor:user-ayse', { room: 'floor', participantUserId: 'user-ayse' });

    expect(states.map((event) => `${event.key}:${event.status}`)).toEqual([
      'main:connecting',
      'main:connected',
      'floor:user-ayse:connecting',
      'floor:user-ayse:connected'
    ]);
    expect(localTracks.map((event) => `${event.key}:${event.kind}`)).toEqual([
      'main:video',
      'main:audio'
    ]);
    expect(remoteTracks.map((event) => `${event.key}:${event.kind}`)).toEqual([
      'floor:user-ayse:video'
    ]);
    expect(options.requestToken).not.toHaveBeenCalled();

    const localVideo = localTracks[0].track as { stop: ReturnType<typeof vi.fn> };
    await adapter.closeAll();
    expect(localVideo.stop).toHaveBeenCalled();
    expect(removed).toEqual([{ key: 'floor:user-ayse', kind: 'video' }]);
    expect(localTracks.slice(-2)).toEqual([
      { key: 'main', kind: 'video', track: null },
      { key: 'main', kind: 'audio', track: null }
    ]);
    expect(adapter.keys()).toEqual([]);
  });

  it('tracks source toggles and refreshes through the same deterministic state', async () => {
    setPreset({ local: { key: 'main', kinds: ['video'] } });
    const localTracks: Array<{ key: string; kind: string; track: unknown }> = [];
    const states: Array<{ key: string; status: string }> = [];
    const options: LiveKitMediaAdapterOptions = {
      ...baseOptions(),
      onLocalTrack: (event) => localTracks.push(event),
      onState: (event) => states.push(event)
    };
    const factory = vi.fn((kind: 'video' | 'audio') => fakeTrack(kind));
    const adapter = createMediaAdapter(options, factory);

    await adapter.open('main', { room: 'main', publishSources: [] });
    await adapter.setSources('main', ['microphone']);
    expect(localTracks.map((event) => `${event.kind}:${event.track ? 'on' : 'off'}`)).toEqual([
      'video:on',
      'video:off',
      'audio:on'
    ]);
    expect(factory).toHaveBeenCalledWith('video');
    expect(factory).toHaveBeenCalledWith('audio');

    states.length = 0;
    await adapter.refresh('main');
    expect(states.map((event) => event.status)).toEqual([
      'disconnected',
      'connecting',
      'connected'
    ]);
    expect(adapter.isOpen('main')).toBe(true);
  });
});
