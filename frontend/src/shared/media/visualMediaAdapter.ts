import type { TrainingMediaSource } from '../api/client';
import type {
  LiveKitMediaAdapterOptions,
  MediaConnectionSpec,
  MediaKind
} from './liveKitAdapter';

export interface VisualMediaLocalPreset {
  key: string;
  kinds: MediaKind[];
}

export interface VisualMediaRemotePreset {
  key: string;
  kind: MediaKind;
}

export interface VisualMediaPreset {
  local?: VisualMediaLocalPreset;
  remote?: VisualMediaRemotePreset[];
  audioBlocked?: boolean;
}

export type VisualTrackFactory = (kind: MediaKind) => MediaStreamTrack | null;

interface VisualConnection {
  spec: MediaConnectionSpec;
  local: Map<MediaKind, MediaStreamTrack>;
  remote: Map<MediaKind, MediaStreamTrack>;
}

const trackCleanup = new WeakMap<MediaStreamTrack, () => void>();

let sharedAudioContext: AudioContext | null = null;

function audioContext(): AudioContext | null {
  if (typeof window === 'undefined') {
    return null;
  }
  const ctor =
    window.AudioContext ??
    (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
  if (!ctor) {
    return null;
  }
  if (!sharedAudioContext || sharedAudioContext.state === 'closed') {
    sharedAudioContext = new ctor();
  }
  return sharedAudioContext;
}

function createVideoTrack(): MediaStreamTrack | null {
  if (typeof document === 'undefined' || typeof HTMLCanvasElement === 'undefined') {
    return null;
  }
  const canvas = document.createElement('canvas');
  if (typeof canvas.captureStream !== 'function') {
    return null;
  }
  canvas.width = 320;
  canvas.height = 180;
  const context = canvas.getContext('2d');
  const draw = () => {
    if (!context) {
      return;
    }
    context.fillStyle = '#102a43';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.fillStyle = '#f6c343';
    context.fillRect(24, 24, 120, 16);
    context.beginPath();
    context.arc(260, 90, 40, 0, Math.PI * 2);
    context.fill();
    context.fillStyle = '#d9e2ec';
    context.fillRect(24, 64, 150, 12);
    context.fillRect(24, 90, 110, 12);
  };
  draw();
  const stream = canvas.captureStream(5);
  const track = stream.getVideoTracks()[0] ?? null;
  if (!track) {
    return null;
  }
  const timer = setInterval(draw, 100);
  trackCleanup.set(track, () => {
    clearInterval(timer);
    track.stop();
  });
  return track;
}

function createAudioTrack(): MediaStreamTrack | null {
  const context = audioContext();
  if (!context) {
    return null;
  }
  try {
    const oscillator = context.createOscillator();
    const destination = context.createMediaStreamDestination();
    oscillator.frequency.value = 440;
    oscillator.connect(destination);
    oscillator.start();
    const track = destination.stream.getAudioTracks()[0] ?? null;
    if (!track) {
      oscillator.stop();
      oscillator.disconnect();
      return null;
    }
    trackCleanup.set(track, () => {
      try {
        oscillator.stop();
        oscillator.disconnect();
      } catch {
        // zaten durdurulmuş olabilir
      }
      track.stop();
    });
    return track;
  } catch {
    return null;
  }
}

export function defaultVisualTrackFactory(kind: MediaKind): MediaStreamTrack | null {
  return kind === 'video' ? createVideoTrack() : createAudioTrack();
}

/**
 * Yalnız görsel galeri harness'ının `window.__KS_VISUAL_MEDIA__` bayrağıyla etkinleşen deterministik
 * medya adaptörü: LiveKit, ağ, kamera/mikrofon izni kullanmaz; track'leri tariften üretir.
 */
export class VisualMediaAdapter {
  private readonly connections = new Map<string, VisualConnection>();
  private readonly trackFactory: VisualTrackFactory;

  constructor(
    private readonly options: LiveKitMediaAdapterOptions,
    private readonly preset: VisualMediaPreset,
    trackFactory?: VisualTrackFactory
  ) {
    this.trackFactory = trackFactory ?? defaultVisualTrackFactory;
  }

  isOpen(key: string): boolean {
    return this.connections.has(key);
  }

  keys(): string[] {
    return [...this.connections.keys()];
  }

  async open(key: string, spec: MediaConnectionSpec): Promise<void> {
    const existing = this.connections.get(key);
    if (existing) {
      this.disconnect(key, existing);
    }
    this.options.onState?.({ key, status: 'connecting' });
    const connection: VisualConnection = {
      spec: { ...spec, publishSources: [...(spec.publishSources ?? [])] },
      local: new Map(),
      remote: new Map()
    };
    this.connections.set(key, connection);
    this.options.onState?.({ key, status: 'connected' });

    if (this.preset.local?.key === key) {
      for (const kind of this.preset.local.kinds) {
        const track = this.trackFactory(kind);
        if (track) {
          connection.local.set(kind, track);
          this.options.onLocalTrack?.({ key, kind, track });
        }
      }
    }

    for (const entry of this.preset.remote ?? []) {
      if (entry.key !== key) {
        continue;
      }
      const track = this.trackFactory(entry.kind);
      if (track) {
        connection.remote.set(entry.kind, track);
        this.options.onRemoteTrack?.({
          key,
          identity: 'visual-remote',
          kind: entry.kind,
          track
        });
      }
    }
  }

  async setSources(key: string, sources: TrainingMediaSource[]): Promise<void> {
    const connection = this.connections.get(key);
    if (!connection) {
      return;
    }
    connection.spec.publishSources = [...sources];
    const desired = new Set(sources);
    for (const source of ['camera', 'microphone'] as TrainingMediaSource[]) {
      const kind: MediaKind = source === 'camera' ? 'video' : 'audio';
      const existing = connection.local.get(kind);
      if (desired.has(source) && !existing) {
        const track = this.trackFactory(kind);
        if (track) {
          connection.local.set(kind, track);
          this.options.onLocalTrack?.({ key, kind, track });
        }
      } else if (!desired.has(source) && existing) {
        connection.local.delete(kind);
        this.release(existing);
        this.options.onLocalTrack?.({ key, kind, track: null });
      }
    }
  }

  async refresh(key: string): Promise<void> {
    const connection = this.connections.get(key);
    if (!connection) {
      return;
    }
    const spec = connection.spec;
    this.disconnect(key, connection);
    await this.open(key, spec);
  }

  async refreshAll(): Promise<void> {
    for (const key of [...this.connections.keys()]) {
      await this.refresh(key);
    }
  }

  async close(key: string): Promise<void> {
    const connection = this.connections.get(key);
    if (!connection) {
      return;
    }
    this.disconnect(key, connection);
  }

  async closeAll(): Promise<void> {
    for (const key of [...this.connections.keys()]) {
      const connection = this.connections.get(key);
      if (connection) {
        this.disconnect(key, connection);
      }
    }
  }

  private release(track: MediaStreamTrack): void {
    const cleanup = trackCleanup.get(track);
    if (cleanup) {
      trackCleanup.delete(track);
      cleanup();
      return;
    }
    try {
      track.stop();
    } catch {
      // yok say
    }
  }

  private disconnect(key: string, connection: VisualConnection): void {
    this.connections.delete(key);
    for (const [kind, track] of connection.local) {
      this.release(track);
      this.options.onLocalTrack?.({ key, kind, track: null });
    }
    connection.local.clear();
    for (const [kind, track] of connection.remote) {
      this.release(track);
      this.options.onRemoteTrackRemoved?.({ key, kind });
    }
    connection.remote.clear();
    this.options.onState?.({ key, status: 'disconnected' });
  }
}
