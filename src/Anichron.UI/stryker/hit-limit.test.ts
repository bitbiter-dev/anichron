import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { test } from 'node:test';
import { pathToFileURL } from 'node:url';

type Reached = (
  hitCount: number,
  hitLimit: number,
) => { status: string; reason: string } | undefined;

async function installedHitLimit(): Promise<Reached> {
  const fromCore = createRequire(createRequire(import.meta.url).resolve('@stryker-mutator/core'));
  const helpers = (await import(
    pathToFileURL(fromCore.resolve('@stryker-mutator/api/test-runner')).href
  )) as { determineHitLimitReached: Reached };
  return helpers.determineHitLimitReached;
}

void test('the installed StrykerJS gives a hit-limit timeout the reason WallClockTimeout reads', async () => {
  const reached = await installedHitLimit();
  const fixture = readFileSync(new URL('hit-limit.fixture.txt', import.meta.url), 'utf8').trimEnd();

  assert.equal(reached(302, 300)?.reason, fixture);
});
