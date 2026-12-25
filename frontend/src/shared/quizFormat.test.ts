import { describe, expect, it } from 'vitest';
import { LETTERS, formatTemplate, letterAt } from './quizFormat';

describe('quizFormat', () => {
  it('maps option indexes to A–F letters with a safe fallback', () => {
    expect(LETTERS).toEqual(['A', 'B', 'C', 'D', 'E', 'F']);
    expect([0, 1, 2, 3, 4, 5].map(letterAt)).toEqual(['A', 'B', 'C', 'D', 'E', 'F']);
    expect(letterAt(6)).toBe('?');
    expect(letterAt(-1)).toBe('?');
  });

  it('replaces template placeholders for string and number values', () => {
    expect(formatTemplate('Soru {order} / {total}', { order: 2, total: 5 })).toBe('Soru 2 / 5');
    expect(formatTemplate('{count} / {max} seçildi', { count: 0, max: 50 })).toBe(
      '0 / 50 seçildi'
    );
    expect(formatTemplate('{name} — {unknown}', { name: 'Ali' })).toBe('Ali — {unknown}');
  });
});
