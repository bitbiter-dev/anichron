import { describe, expect, it } from 'vitest';
import { sendInChunks } from './chunks';

describe('sendInChunks', () => {
  it('sends no empty chunk after a full one', async () => {
    const sent: number[] = [];
    const ids = Array.from({ length: 2000 }, (_, index) => `id-${String(index)}`);

    await sendInChunks(
      ids,
      1000,
      (chunk) => {
        sent.push(chunk.length);
        return Promise.resolve(chunk);
      },
      () => undefined,
    );

    expect(sent).toEqual([1000, 1000]);
  });
});
