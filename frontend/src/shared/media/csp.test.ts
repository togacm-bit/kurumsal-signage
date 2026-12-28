import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';

function indexHtml(): string {
  try {
    return readFileSync('index.html', 'utf8');
  } catch {
    return readFileSync('frontend/index.html', 'utf8');
  }
}

function contentSecurityPolicy(): string {
  const match = indexHtml().match(/http-equiv="Content-Security-Policy"\s+content="([^"]+)"/);
  expect(match).not.toBeNull();
  return match![1];
}

describe('Content-Security-Policy', () => {
  it('allows only self ws wss and https connect sources for livekit', () => {
    const policy = contentSecurityPolicy();
    const connect = policy
      .split(';')
      .map((part) => part.trim())
      .find((part) => part.startsWith('connect-src '));
    expect(connect).toBe("connect-src 'self' ws: wss: https:");

    const directives = new Map(
      policy
        .split(';')
        .map((part) => part.trim())
        .filter((part) => part.length > 0)
        .map((part) => {
          const [name, ...values] = part.split(/\s+/);
          return [name, values] as const;
        })
    );
    expect(directives.get('default-src')).toEqual(["'self'"]);
    expect(directives.get('script-src')).toEqual(["'self'"]);
    expect(directives.get('media-src')).toEqual(["'self'"]);
    expect(directives.get('object-src')).toEqual(["'none'"]);
    expect(directives.get('base-uri')).toEqual(["'self'"]);
    expect(directives.get('form-action')).toEqual(["'none'"]);
  });
});
