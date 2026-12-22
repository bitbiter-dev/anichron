import assert from 'node:assert/strict';
import { relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { strykerPlugins } from '@stryker-mutator/vitest-runner';
import type { Vitest } from 'vitest/node';
import { testsOf, recordedWorker } from './fixtures/tasks.ts';

const config = fileURLToPath(new URL('./fixtures/vitest.config.ts', import.meta.url));
const sandboxFileName = fileURLToPath(new URL('./fixtures/worker.fixture.ts', import.meta.url));
const kills = fileURLToPath(new URL('./fixtures/kills.fixture.ts', import.meta.url));
const killer = 'guarded > fails under its mutant';

interface Runner {
  ctx: Vitest;
  init(): Promise<void>;
  dryRun(options: object): Promise<{ status: string; errorMessage?: string }>;
  mutantRun(
    options: object,
  ): Promise<{ status: string; killedBy?: string[]; failureMessage?: string }>;
  dispose(): Promise<void>;
}

function createRunner() {
  const plugin = (strykerPlugins as readonly { name: string; factory: unknown }[]).find(
    ({ name }) => name === 'vitest',
  );
  assert.ok(plugin);
  const options = { vitest: { configFile: config, related: false }, disableBail: false };
  const log = { isDebugEnabled: () => false, debug() {}, warn() {} };
  const injector = {
    provideValue: (_: string, namespace: string) => ({
      injectClass: (Class: new (...args: unknown[]) => Runner) =>
        new Class(options, log, namespace),
    }),
  };
  return (plugin.factory as (injector: unknown) => Runner)(injector);
}

function ran(runner: Runner) {
  return runner.ctx.state
    .getFiles()
    .flatMap(testsOf)
    .filter((task) => task.result?.state === 'pass')
    .map((task) => ({ name: task.name, worker: recordedWorker(task) }));
}

function workerOf(runner: Runner) {
  const workers = new Set(ran(runner).map(({ worker }) => worker));
  assert.equal(workers.size, 1, 'the run passed no test, or passed them on several workers');
  const [worker] = workers;
  assert.ok(worker !== undefined);
  return worker;
}

let mutant = 0;

async function mutantRun(runner: Runner, activation: 'runtime' | 'static', testFilter?: string[]) {
  mutant++;
  const result = await runner.mutantRun({
    activeMutant: { id: String(mutant) },
    mutantActivation: activation,
    reloadEnvironment: activation === 'static',
    sandboxFileName,
    testFilter,
    timeout: 60_000,
  });
  assert.equal(result.status, 'survived');
  return workerOf(runner);
}

function runAs(runner: Runner, id: string) {
  return runner.mutantRun({
    activeMutant: { id },
    mutantActivation: 'runtime',
    reloadEnvironment: false,
    sandboxFileName,
    testFilter: [`${relative(process.cwd(), kills)}#${killer}`],
    timeout: 60_000,
  });
}

async function withRunner(body: (runner: Runner) => Promise<void>) {
  const runner = createRunner();
  await runner.init();
  try {
    await body(runner);
  } finally {
    await runner.dispose();
    process.exitCode = undefined;
  }
}

void test('runs hot-swappable mutants on one kept worker, and a static mutant and the run after it each on a fresh one', async () => {
  await withRunner(async (runner) => {
    const filter = ['worker.fixture.ts#alpha'];
    const dry = await runner.dryRun({
      files: [],
      testFiles: [sandboxFileName],
      coverageAnalysis: 'perTest',
    });
    assert.equal(dry.status, 'complete');
    const dryRun = workerOf(runner);

    const hot = [
      await mutantRun(runner, 'runtime', filter),
      await mutantRun(runner, 'runtime', filter),
    ];
    const staticRun = await mutantRun(runner, 'static', filter);
    const after = await mutantRun(runner, 'runtime', filter);

    assert.equal(hot[0], hot[1]);
    assert.equal(new Set([dryRun, hot[0], staticRun, after]).size, 4);
  });
});

void test('runs only the filtered test, found inside its describe', async () => {
  await withRunner(async (runner) => {
    await mutantRun(runner, 'runtime', ['worker.fixture.ts#nested > beta']);

    assert.deepEqual(
      ran(runner).map(({ name }) => name),
      ['beta'],
    );
  });
});

void test('runs nothing for a filter that names no test file, and reports no test', async () => {
  await withRunner(async (runner) => {
    const result = await runner.mutantRun({
      activeMutant: { id: '0' },
      mutantActivation: 'runtime',
      reloadEnvironment: false,
      sandboxFileName,
      testFilter: ['missing.fixture.ts#nothing'],
      timeout: 60_000,
    });

    assert.equal(result.status, 'survived');
    assert.deepEqual(ran(runner), []);
  });
});

const rejects = fileURLToPath(new URL('./fixtures/rejects.fixture.ts', import.meta.url));

void test('fails the tests of the file an unhandled rejection came from, so the mutant is killed', async () => {
  await withRunner(async (runner) => {
    const result = await runner.mutantRun({
      activeMutant: { id: '0' },
      mutantActivation: 'runtime',
      reloadEnvironment: false,
      sandboxFileName: rejects,
      testFilter: ['rejects.fixture.ts#passes but leaves a rejection'],
      timeout: 60_000,
    });

    assert.equal(result.status, 'killed');
    assert.deepEqual(result.killedBy, [
      'stryker/fixtures/rejects.fixture.ts#passes but leaves a rejection',
    ]);
    assert.match(
      String(result.failureMessage),
      /^Unhandled Rejection: TypeError: rejected on purpose/,
    );
  });
});

void test('reports an unhandled rejection in a dry run as an error that names it', async () => {
  await withRunner(async (runner) => {
    const result = await runner.dryRun({
      files: [],
      testFiles: [rejects],
      coverageAnalysis: 'perTest',
    });

    assert.equal(result.status, 'error');
    assert.match(
      String(result.errorMessage),
      /^An error occurred outside of a test run: Unhandled Rejection: TypeError: rejected on purpose/,
    );
  });
});

void test('kills a mutant by a filtered test inside a describe, on the kept worker that ran a survivor', async () => {
  await withRunner(async (runner) => {
    const survived = await runAs(runner, 'survives');
    const survivor = workerOf(runner);
    const killed = await runAs(runner, 'killed');

    assert.equal(survived.status, 'survived');
    assert.deepEqual(
      { status: killed.status, killedBy: killed.killedBy },
      { status: 'killed', killedBy: [`${relative(process.cwd(), kills)}#${killer}`] },
    );
    assert.equal((await runAs(runner, 'survives')).status, 'survived');
    assert.equal(workerOf(runner), survivor);
    process.exitCode = undefined;
  });
});
