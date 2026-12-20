import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { BaseSequencer, createVitest, type TestSpecification, type Vitest } from 'vitest/node';
import type { RunnerTask } from 'vitest';
import { keptThreads } from './kept-threads.ts';

const root = fileURLToPath(new URL('./fixtures/', import.meta.url));
const config = `${root}vitest.config.ts`;

class InOrder extends BaseSequencer {
  override sort(files: TestSpecification[]) {
    return Promise.resolve(files);
  }
}

function testsOf(task: RunnerTask): RunnerTask[] {
  return task.type === 'test' ? [task] : task.tasks.flatMap(testsOf);
}

async function run(vitest: Vitest, ...files: string[]) {
  vitest.state.filesMap.clear();
  const [project] = vitest.projects;
  assert.ok(project);
  await vitest.runTestSpecifications(
    files.map((file) => project.createSpecification(`${root}${file}`)),
  );
  return vitest.state
    .getFiles()
    .flatMap(testsOf)
    .map((ran) => [ran.name, ran.result?.state ?? 'not run']);
}

async function withVitest(body: (vitest: Vitest) => Promise<void>) {
  const pool = keptThreads();
  const vitest = await createVitest({
    root,
    config,
    pool,
    watch: false,
    maxWorkers: 1,
    sequence: { sequencer: InOrder },
  });
  try {
    await body(vitest);
  } finally {
    await vitest.close();
    await pool.close();
    process.exitCode = undefined;
  }
}

void test('runs nothing after a failing test, in its file or the next', async () => {
  await withVitest(async (vitest) => {
    const ran = await run(vitest, 'fails.fixture.ts', 'worker.fixture.ts');

    assert.deepEqual(ran, [
      ['fails', 'fail'],
      ['after the failure', 'not run'],
      ['alpha', 'not run'],
      ['beta', 'not run'],
    ]);
  });
});

void test('runs every test of the next run on the same worker after a run that bailed', async () => {
  await withVitest(async (vitest) => {
    await run(vitest, 'fails.fixture.ts');

    const ran = await run(vitest, 'worker.fixture.ts');

    assert.deepEqual(ran, [
      ['alpha', 'pass'],
      ['beta', 'pass'],
    ]);
  });
});

void test('runs every test when bail is disabled', async () => {
  await withVitest(async (vitest) => {
    vitest.provide('disableBail', true);

    const ran = await run(vitest, 'fails.fixture.ts', 'worker.fixture.ts');

    assert.deepEqual(ran, [
      ['fails', 'fail'],
      ['after the failure', 'pass'],
      ['alpha', 'pass'],
      ['beta', 'pass'],
    ]);
  });
});
