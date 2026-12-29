import { Room, RoomEvent } from 'livekit-client';
import type { TrainingMediaSource, TrainingMediaTokenRequest } from '../api/client';

export type MediaKind = 'video' | 'audio';
export type MediaConnectionStatus =
  | 'connecting'
  | 'connected'
  | 'reconnecting'
  | 'disconnected';
export type MediaErrorCode =
  | 'permission_denied'
  | 'device_not_found'
  | 'device_busy'
  | 'connection_failed'
  | 'publish_failed';

export interface MediaRemoteTrack {
  key: string;
  identity: string;
  kind: MediaKind;
  track: MediaStreamTrack;
}

export interface MediaLocalTrack {
  key: string;
  kind: MediaKind;
  track: MediaStreamTrack | null;
}

export interface MediaConnectionState {
  key: string;
  status: MediaConnectionStatus;
}

export interface MediaAdapterError {
  key: string;
  code: MediaErrorCode;
  source?: TrainingMediaSource;
}

export interface MediaConnectionSpec {
  room: 'main' | 'floor';
  participantUserId?: string;
  publishSources?: TrainingMediaSource[];
}

export interface LiveKitMediaAdapterOptions {
  requestToken: (request: TrainingMediaTokenRequest) => Promise<{
    url: string;
    room: string;
    token: string;
    expiresAtUtc: string;
  }>;
  onRemoteTrack?: (event: MediaRemoteTrack) => void;
  onRemoteTrackRemoved?: (event: { key: string; kind: MediaKind }) => void;
  onLocalTrack?: (event: MediaLocalTrack) => void;
  onState?: (event: MediaConnectionState) => void;
  onStateConflict?: (event: { key: string }) => void;
  onError?: (error: MediaAdapterError) => void;
}

interface ActiveConnection {
  key: string;
  spec: MediaConnectionSpec;
  room: Room;
  published: Set<TrainingMediaSource>;
  closing: boolean;
}

interface LocalParticipantControls {
  setCameraEnabled(
    enabled: boolean
  ): Promise<{ track?: { mediaStreamTrack?: MediaStreamTrack } } | undefined>;
  setMicrophoneEnabled(
    enabled: boolean
  ): Promise<{ track?: { mediaStreamTrack?: MediaStreamTrack } } | undefined>;
}

function kindOf(source: TrainingMediaSource): MediaKind {
  return source === 'camera' ? 'video' : 'audio';
}

function errorCodeOf(error: unknown): MediaErrorCode {
  const name =
    error instanceof DOMException ? error.name : ((error as { name?: string } | null)?.name ?? '');
  if (name === 'NotAllowedError' || name === 'PermissionDeniedError' || name === 'SecurityError') {
    return 'permission_denied';
  }
  if (name === 'NotFoundError' || name === 'DevicesNotFoundError' || name === 'OverconstrainedError') {
    return 'device_not_found';
  }
  if (name === 'NotReadableError' || name === 'TrackStartError' || name === 'AbortError') {
    return 'device_busy';
  }
  return 'publish_failed';
}

function isStateConflict(error: unknown): boolean {
  const status = (error as { status?: number } | null)?.status;
  const code = (error as { code?: string } | null)?.code;
  return (
    status === 409 &&
    (code === 'media_channel_closed' ||
      code === 'floor_not_granted' ||
      code === 'not_joined' ||
      code === 'floor_request_not_found' ||
      code === 'media_consent_required' ||
      code === 'operation_conflict')
  );
}

function remoteMediaTrack(track: unknown): { kind: MediaKind; track: MediaStreamTrack } | null {
  const candidate = track as { kind?: string; mediaStreamTrack?: MediaStreamTrack } | null;
  if (!candidate || (candidate.kind !== 'video' && candidate.kind !== 'audio')) {
    return null;
  }
  const media = candidate.mediaStreamTrack ?? (track as MediaStreamTrack);
  if (!media) {
    return null;
  }
  return { kind: candidate.kind, track: media };
}

/**
 * On-prem LiveKit SFU için ince istemci sarmalayıcısı (spec 0035, ADR 0002). Sunucudan gelen
 * URL/jeton dışında adres kullanmaz; her oda için kısa ömürlü jetonu yeniden alır, yerel
 * yayın kaynaklarını rıza koşuluna göre açar/kapatır ve `MediaChanged` sonrası taze jetonla
 * yeniden bağlanıp önceki kaynakları geri yükler.
 */
export class LiveKitMediaAdapter {
  private readonly connections = new Map<string, ActiveConnection>();
  private closed = false;

  constructor(private readonly options: LiveKitMediaAdapterOptions) {}

  isOpen(key: string): boolean {
    const entry = this.connections.get(key);
    return entry !== undefined && !entry.closing;
  }

  keys(): string[] {
    return [...this.connections.keys()];
  }

  private state(key: string, status: MediaConnectionStatus): void {
    this.options.onState?.({ key, status });
  }

  private emitError(key: string, code: MediaErrorCode, source?: TrainingMediaSource): void {
    this.options.onError?.({ key, code, source });
  }

  async open(key: string, spec: MediaConnectionSpec, fresh = false): Promise<void> {
    this.closed = false;
    const existing = this.connections.get(key);
    if (existing) {
      await this.disconnectEntry(existing);
    }

    this.state(key, 'connecting');
    let token;
    try {
      token = await this.options.requestToken({
        room: spec.room,
        participantUserId: spec.participantUserId ?? null
      });
    } catch (error) {
      if (isStateConflict(error)) {
        this.options.onStateConflict?.({ key });
      } else {
        this.emitError(key, 'connection_failed');
      }
      this.state(key, 'disconnected');
      return;
    }

    if (this.closed) {
      return;
    }

    const room = new Room();
    const entry: ActiveConnection = {
      key,
      spec: { ...spec, publishSources: [...(spec.publishSources ?? [])] },
      room,
      published: new Set(),
      closing: false
    };
    this.connections.set(key, entry);
    this.bindRoomEvents(entry);

    try {
      await room.connect(token.url, token.token);
    } catch {
      this.connections.delete(key);
      this.emitError(key, 'connection_failed');
      this.state(key, 'disconnected');
      return;
    }

    if (this.closed || entry.closing) {
      await this.disconnectEntry(entry);
      return;
    }

    this.state(key, 'connected');
    if (fresh && entry.spec.publishSources && entry.spec.publishSources.length > 0) {
      await this.applySources(entry);
    } else if (entry.spec.publishSources && entry.spec.publishSources.length > 0) {
      await this.setSources(key, entry.spec.publishSources);
    }
  }

  async setSources(key: string, sources: TrainingMediaSource[]): Promise<void> {
    const entry = this.connections.get(key);
    if (!entry) {
      return;
    }
    entry.spec.publishSources = [...sources];
    await this.applySources(entry);
  }

  async refresh(key: string): Promise<void> {
    const entry = this.connections.get(key);
    if (!entry) {
      return;
    }
    const spec = { ...entry.spec, publishSources: [...(entry.spec.publishSources ?? [])] };
    this.connections.delete(key);
    await this.disconnectEntry(entry);
    await this.open(key, spec, true);
  }

  async refreshAll(): Promise<void> {
    const keys = [...this.connections.keys()];
    for (const key of keys) {
      await this.refresh(key);
    }
  }

  async close(key: string): Promise<void> {
    const entry = this.connections.get(key);
    if (!entry) {
      return;
    }
    this.connections.delete(key);
    await this.disconnectEntry(entry);
  }

  async closeAll(): Promise<void> {
    this.closed = true;
    const entries = [...this.connections.values()];
    this.connections.clear();
    for (const entry of entries) {
      await this.disconnectEntry(entry);
    }
  }

  private bindRoomEvents(entry: ActiveConnection): void {
    const { room } = entry;
    room.on(
      RoomEvent.TrackSubscribed,
      (
        track: unknown,
        _publication: unknown,
        participant: { identity?: string } | undefined
      ) => {
        const remote = remoteMediaTrack(track);
        if (!remote) {
          return;
        }
        this.options.onRemoteTrack?.({
          key: entry.key,
          identity: participant?.identity ?? '',
          kind: remote.kind,
          track: remote.track
        });
      }
    );
    room.on(RoomEvent.TrackUnsubscribed, (track: unknown) => {
      const remote = remoteMediaTrack(track);
      if (remote) {
        this.options.onRemoteTrackRemoved?.({ key: entry.key, kind: remote.kind });
      }
    });
    room.on(RoomEvent.Reconnecting, () => this.state(entry.key, 'reconnecting'));
    room.on(RoomEvent.Reconnected, () => this.state(entry.key, 'connected'));
    room.on(RoomEvent.Disconnected, () => {
      if (!entry.closing && this.connections.get(entry.key) === entry) {
        this.state(entry.key, 'disconnected');
      }
    });
  }

  private async applySources(entry: ActiveConnection): Promise<void> {
    const desired = new Set(entry.spec.publishSources ?? []);
    const controls = entry.room.localParticipant as unknown as LocalParticipantControls;
    for (const source of ['camera', 'microphone'] as TrainingMediaSource[]) {
      const want = desired.has(source);
      const has = entry.published.has(source);
      if (want === has) {
        continue;
      }
      try {
        const publication =
          source === 'camera'
            ? await controls.setCameraEnabled(want)
            : await controls.setMicrophoneEnabled(want);
        if (want) {
          entry.published.add(source);
          const track = publication?.track?.mediaStreamTrack ?? null;
          this.options.onLocalTrack?.({ key: entry.key, kind: kindOf(source), track });
        } else {
          entry.published.delete(source);
          this.options.onLocalTrack?.({ key: entry.key, kind: kindOf(source), track: null });
        }
      } catch (error) {
        this.emitError(entry.key, errorCodeOf(error), source);
      }
    }
  }

  private async disconnectEntry(entry: ActiveConnection): Promise<void> {
    entry.closing = true;
    for (const source of [...entry.published]) {
      this.options.onLocalTrack?.({ key: entry.key, kind: kindOf(source), track: null });
    }
    entry.published.clear();
    try {
      await entry.room.disconnect(true);
    } catch {
      // Bağlantı zaten kopmuş olabilir; temizlik devam eder.
    }
    this.state(entry.key, 'disconnected');
  }
}
