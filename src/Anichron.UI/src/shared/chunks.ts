export interface Chunked {
  sent: readonly string[];
  applied: ReadonlySet<string>;
  unsent: readonly string[];
  error?: unknown;
}

export async function sendInChunks(
  ids: readonly string[],
  size: number,
  send: (chunk: readonly string[]) => Promise<readonly string[]>,
  onSent: (chunk: readonly string[]) => void,
): Promise<Chunked> {
  const applied = new Set<string>();
  for (let start = 0; start < ids.length; start += size) {
    const chunk = ids.slice(start, start + size);
    try {
      for (const id of await send(chunk)) applied.add(id);
    } catch (error) {
      return { sent: ids.slice(0, start), applied, unsent: ids.slice(start), error };
    }
    onSent(chunk);
  }
  return { sent: ids, applied, unsent: [] };
}
