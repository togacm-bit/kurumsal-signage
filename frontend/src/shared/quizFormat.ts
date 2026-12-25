export const LETTERS = ['A', 'B', 'C', 'D', 'E', 'F'];

export function letterAt(index: number): string {
  return LETTERS[index] ?? '?';
}

export function formatTemplate(template: string, values: Record<string, string | number>): string {
  return Object.entries(values).reduce(
    (result, [key, value]) => result.replace(`{${key}}`, String(value)),
    template
  );
}
