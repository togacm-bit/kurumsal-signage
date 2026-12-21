import { describe, expect, it } from 'vitest';
import { formatIstanbulDateTime, optionLetter } from './signageBroadcastFormat';

describe('signageBroadcastFormat', () => {
  it('formats UTC timestamps in Europe/Istanbul as dd.MM.yyyy HH:mm', () => {
    expect(formatIstanbulDateTime('2026-12-20T10:05:00Z')).toBe('20.12.2026 13:05');
    expect(formatIstanbulDateTime('2026-07-01T22:30:00Z')).toBe('02.07.2026 01:30');
  });

  it('returns an empty string for an invalid timestamp', () => {
    expect(formatIstanbulDateTime('not-a-date')).toBe('');
  });

  it('maps zero-based option indexes to letters', () => {
    expect(optionLetter(0)).toBe('A');
    expect(optionLetter(1)).toBe('B');
    expect(optionLetter(5)).toBe('F');
  });
});
