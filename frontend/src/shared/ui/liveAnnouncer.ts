export type LiveTone = 'status' | 'alert';

interface LiveAnnouncement {
  tone: LiveTone;
  text: string;
}

const ANNOUNCER_ATTRIBUTE = 'data-ks-live-announcer';
const TONE_ATTRIBUTE = 'data-ks-live-tone';

const announcements = new Map<string, LiveAnnouncement>();

function createRegion(tone: LiveTone): HTMLDivElement {
  const region = document.createElement('div');
  region.setAttribute('role', tone);
  region.setAttribute('aria-live', tone === 'alert' ? 'assertive' : 'polite');
  region.setAttribute('aria-atomic', 'true');
  region.setAttribute(TONE_ATTRIBUTE, tone);
  return region;
}

function ensureLiveAnnouncer(): HTMLElement {
  const existing = document.querySelector<HTMLElement>(`[${ANNOUNCER_ATTRIBUTE}]`);
  if (existing) {
    return existing;
  }

  const root = document.createElement('div');
  root.className = 'ks-visually-hidden';
  root.setAttribute(ANNOUNCER_ATTRIBUTE, '');
  root.appendChild(createRegion('status'));
  root.appendChild(createRegion('alert'));
  document.body.appendChild(root);
  return root;
}

function regionFor(tone: LiveTone): HTMLElement | null {
  ensureLiveAnnouncer();
  return document.querySelector<HTMLElement>(
    `[${ANNOUNCER_ATTRIBUTE}] [${TONE_ATTRIBUTE}="${tone}"]`
  );
}

function renderTone(tone: LiveTone): void {
  const region = regionFor(tone);
  if (!region) {
    return;
  }

  const text = [...announcements.values()]
    .filter((announcement) => announcement.tone === tone)
    .map((announcement) => announcement.text)
    .join(' ');
  region.textContent = text;
}

export function announce(id: string, tone: LiveTone, text: string): void {
  const normalized = text.replace(/\s+/g, ' ').trim();
  const previous = announcements.get(id);

  if (!normalized) {
    removeAnnouncement(id);
    return;
  }

  if (previous && previous.tone !== tone) {
    announcements.delete(id);
    renderTone(previous.tone);
  }

  announcements.set(id, { tone, text: normalized });
  renderTone(tone);
}

export function removeAnnouncement(id: string): void {
  const previous = announcements.get(id);
  if (!previous) {
    return;
  }

  announcements.delete(id);
  renderTone(previous.tone);
}

if (typeof document !== 'undefined' && document.body) {
  ensureLiveAnnouncer();
}
