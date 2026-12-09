const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function guidOf(value: unknown): string | undefined {
  return typeof value === 'string' && guid.test(value) ? value : undefined;
}

export function integerOf(value: unknown): number {
  return Number.isInteger(value) ? (value as number) : Number.NaN;
}
