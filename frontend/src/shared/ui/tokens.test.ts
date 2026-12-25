import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';

function readTokensCss(): string {
  try {
    return readFileSync('src/shared/ui/tokens.css', 'utf8');
  } catch {
    return readFileSync('frontend/src/shared/ui/tokens.css', 'utf8');
  }
}

const css = readTokensCss();

function token(name: string): string {
  const match = css.match(new RegExp(`--ks-color-${name}:\\s*(#[0-9a-fA-F]{6});`));
  if (!match) {
    throw new Error(`Missing color token: ${name}`);
  }
  return match[1];
}

function channel(value: number): number {
  const normalized = value / 255;
  return normalized <= 0.03928 ? normalized / 12.92 : ((normalized + 0.055) / 1.055) ** 2.4;
}

function luminance(hex: string): number {
  const red = parseInt(hex.slice(1, 3), 16);
  const green = parseInt(hex.slice(3, 5), 16);
  const blue = parseInt(hex.slice(5, 7), 16);
  return 0.2126 * channel(red) + 0.7152 * channel(green) + 0.0722 * channel(blue);
}

function contrast(first: string, second: string): number {
  const a = luminance(first);
  const b = luminance(second);
  return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
}

describe('design tokens', () => {
  it('defines semantic color tokens', () => {
    for (const name of [
      'background',
      'surface',
      'text',
      'text-muted',
      'border',
      'primary',
      'on-primary',
      'focus',
      'success',
      'success-background',
      'warning',
      'warning-background',
      'danger',
      'danger-background',
      'info',
      'info-background',
      'board',
      'board-muted',
      'board-rule',
      'accent',
      'accent-ink'
    ]) {
      expect(token(name)).toMatch(/^#[0-9a-fA-F]{6}$/);
    }
  });

  it('keeps text and semantic notice colors at WCAG AA contrast', () => {
    const pairs: [string, string, number][] = [
      ['text', 'surface', 4.5],
      ['text', 'background', 4.5],
      ['text-muted', 'surface', 4.5],
      ['on-primary', 'primary', 4.5],
      ['on-primary', 'danger', 4.5],
      ['success', 'success-background', 4.5],
      ['warning', 'warning-background', 4.5],
      ['danger', 'danger-background', 4.5],
      ['info', 'info-background', 4.5],
      ['primary', 'surface', 4.5],
      ['border', 'surface', 3],
      ['focus', 'surface', 3],
      ['text', 'board', 4.5],
      ['text-muted', 'board', 4.5],
      ['accent-ink', 'accent', 4.5],
      ['accent-ink', 'board', 4.5],
      ['accent', 'board', 3],
      ['board-rule', 'board', 3],
      ['text', 'info-background', 4.5],
      ['text', 'warning-background', 4.5],
      ['text', 'danger-background', 4.5],
      ['text', 'success-background', 4.5]
    ];

    for (const [foreground, background, minimum] of pairs) {
      expect(
        contrast(token(foreground), token(background)),
        `${foreground} on ${background}`
      ).toBeGreaterThanOrEqual(minimum);
    }
  });

  it('defines a display typeface with local fallbacks only', () => {
    const match = css.match(/--ks-font-display:\s*([^;]+);/);
    expect(match).not.toBeNull();
    expect(match![1]).toContain('Bahnschrift');
    expect(match![1]).toContain('system-ui');
  });

  it('defines the shared board status, alert and checkbox classes', () => {
    for (const selector of [
      '.ks-alert-card',
      '.ks-status-badge',
      '.ks-checkbox-list',
      '.ks-choice-list',
      '.ks-answer-list',
      '.ks-answer-row',
      ".ks-answer-row[data-correct='true']",
      '.ks-meta-row',
      '.ks-import-errors',
      '.ks-presentation-frame',
      '.ks-checkbox-row span',
      '.ks-choice-list > li',
      '.ks-participant-list li',
      '.ks-summary-grid',
      '.ks-report-question',
      '.ks-visually-hidden',
      ".ks-alert-card[data-level='Critical']",
      ".ks-status-badge[data-tone='critical']"
    ]) {
      expect(css).toContain(selector);
    }
  });

  it('defines a visible keyboard focus ring', () => {
    const rule = css.match(/:focus-visible\s*\{([^}]*)\}/);
    expect(rule).not.toBeNull();
    expect(rule![1]).toMatch(/outline:\s*3px solid var\(--ks-color-focus\)/);
    expect(rule![1]).toMatch(/outline-offset:\s*2px/);
  });

  it('wraps long unbroken participant names in the active training list', () => {
    const rule = css.match(/\.ks-participant-list li\s*\{([^}]*)\}/);
    expect(rule).not.toBeNull();
    expect(rule![1]).toMatch(/overflow-wrap:\s*anywhere/);
  });

  it('wraps long report text in the board page and summary grid', () => {
    const pageRule = css.match(/\.ks-board-page\s*\{([^}]*)\}/);
    expect(pageRule).not.toBeNull();
    expect(pageRule![1]).toMatch(/overflow-wrap:\s*anywhere/);

    const summaryRule = css.match(/\.ks-summary-grid dd\s*\{([^}]*)\}/);
    expect(summaryRule).not.toBeNull();
    expect(summaryRule![1]).toMatch(/overflow-wrap:\s*anywhere/);
  });

  it('visually hides report table captions without removing them from the accessibility tree', () => {
    const rule = css.match(/\.ks-schedule caption\.ks-visually-hidden\s*\{([^}]*)\}/);
    expect(rule).not.toBeNull();
    expect(rule![1]).toMatch(/position:\s*absolute/);
    expect(rule![1]).toMatch(/width:\s*1px/);
    expect(rule![1]).toMatch(/height:\s*1px/);
    expect(rule![1]).toMatch(/overflow:\s*hidden/);
    expect(rule![1]).toMatch(/clip:\s*rect\(0 0 0 0\)/);
    expect(rule![1]).toMatch(/white-space:\s*nowrap/);
    expect(rule![1]).not.toMatch(/display:\s*none/);
  });

  it('loads no external resources', () => {
    expect(css).not.toMatch(/url\s*\(/i);
    expect(css).not.toMatch(/@import/i);
    expect(css).not.toMatch(/https?:\/\//i);
  });
});
