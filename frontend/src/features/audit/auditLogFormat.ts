import { texts } from '../../shared/texts';

const ISTANBUL_TIME_ZONE = 'Europe/Istanbul';

/** `dd.MM.yyyy HH:mm` in Europe/Istanbul (spec 0016 R-3). */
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

/** Current page range and total, e.g. `1–50 / 123`; empty pages show `0 / total`. */
export function formatPageRange(
  page: number,
  pageSize: number,
  itemCount: number,
  totalCount: number
): string {
  if (itemCount === 0) {
    return texts.auditLogPageRangeEmpty.replace('{total}', String(totalCount));
  }

  const start = (page - 1) * pageSize + 1;
  const end = start + itemCount - 1;
  return texts.auditLogPageRange
    .replace('{start}', String(start))
    .replace('{end}', String(end))
    .replace('{total}', String(totalCount));
}
