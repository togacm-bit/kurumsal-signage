const ISTANBUL_TIME_ZONE = 'Europe/Istanbul';

function istanbulParts(iso: string): Record<string, string> | null {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return null;
  }

  const parts = new Intl.DateTimeFormat('tr-TR', {
    timeZone: ISTANBUL_TIME_ZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23'
  }).formatToParts(date);
  const values: Record<string, string> = {};
  for (const part of parts) {
    if (part.type !== 'literal') {
      values[part.type] = part.value;
    }
  }
  return values;
}

export function formatIstanbulDateTime(iso: string): string {
  const parts = istanbulParts(iso);
  if (!parts) {
    return '';
  }

  return `${parts.day}.${parts.month}.${parts.year} ${parts.hour}:${parts.minute}`;
}

export function formatDuration(seconds: number): string {
  const clamped = Math.max(0, Math.floor(seconds));
  return `${Math.floor(clamped / 60)} dk ${clamped % 60} sn`;
}

export function fallbackExportFileName(startedAtUtc: string): string {
  const parts = istanbulParts(startedAtUtc);
  if (!parts) {
    return 'egitim-raporu.xlsx';
  }

  return `egitim-raporu-${parts.year}${parts.month}${parts.day}-${parts.hour}${parts.minute}.xlsx`;
}
