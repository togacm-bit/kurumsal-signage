import type { TrainingMediaSource } from '../api/client';
import {
  LiveKitMediaAdapter,
  type LiveKitMediaAdapterOptions,
  type MediaConnectionSpec
} from './liveKitAdapter';
import {
  VisualMediaAdapter,
  type VisualMediaPreset,
  type VisualTrackFactory
} from './visualMediaAdapter';

export interface MediaAdapter {
  isOpen(key: string): boolean;
  keys(): string[];
  open(key: string, spec: MediaConnectionSpec): Promise<void>;
  setSources(key: string, sources: TrainingMediaSource[]): Promise<void>;
  refresh(key: string): Promise<void>;
  refreshAll(): Promise<void>;
  close(key: string): Promise<void>;
  closeAll(): Promise<void>;
}

function visualPreset(): VisualMediaPreset | null {
  const value = (globalThis as { __KS_VISUAL_MEDIA__?: unknown }).__KS_VISUAL_MEDIA__;
  return value && typeof value === 'object' ? (value as VisualMediaPreset) : null;
}

export function createMediaAdapter(
  options: LiveKitMediaAdapterOptions,
  trackFactory?: VisualTrackFactory
): MediaAdapter {
  const preset = visualPreset();
  if (preset) {
    return new VisualMediaAdapter(options, preset, trackFactory);
  }
  return new LiveKitMediaAdapter(options);
}
