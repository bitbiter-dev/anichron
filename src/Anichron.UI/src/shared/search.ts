import type { z } from 'zod/mini';

type Search<Key extends string, Value> = undefined extends Value
  ? { [K in Key]?: Value }
  : { [K in Key]: Value };

export function searchOf<Key extends string, Value>(
  search: Record<string, unknown>,
  key: Key,
  schema: z.ZodMiniType<Value>,
) {
  return { [key]: schema.safeParse(search[key]).data } as Search<Key, Value>;
}
