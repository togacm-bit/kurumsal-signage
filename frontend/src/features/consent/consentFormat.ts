const ISTANBUL_TIME_ZONE = 'Europe/Istanbul';

/** `dd.MM.yyyy HH:mm` in Europe/Istanbul (spec 0017 R-6, AC-7). */
export function formatIstanbulDateTime(iso: string): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return '';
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

  return `${values.day}.${values.month}.${values.year} ${values.hour}:${values.minute}`;
}

/** Kullanıcı hücresi: `görünen ad (kullanıcı adı)` ya da kullanıcı kaydı yoksa yalnız kimlik. */
export function formatConsentUser(
  username: string | null,
  displayName: string | null,
  userId: string
): string {
  return displayName && username ? `${displayName} (${username})` : userId;
}
