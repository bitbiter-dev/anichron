import assert from 'node:assert/strict';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { createVitest } from 'vitest/node';

const config = fileURLToPath(new URL('./vitest.config.ts', import.meta.url));

void test("shuffles by the seed in the variable the tool's UiScripts sets", async () => {
  process.env.ANICHRON_SHUFFLE_SEED = '1234567';

  const vitest = await createVitest({ config, watch: false });
  const { shuffle, seed } = vitest.config.sequence;
  await vitest.close();

  assert.equal(shuffle, true);
  assert.equal(seed, 1234567);
});
