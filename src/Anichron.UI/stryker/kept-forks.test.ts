import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { createVitest, type Vitest } from 'vitest/node';
import type { RunnerTask } from 'vitest';
import { keptForks } from './kept-forks.ts';

const root = fileURLToPath(new URL('./fixtures/', import.meta.url));
const config = `${root}vitest.config.ts`;
const exitLimit = 10_000;

interface Ran {
  name: string;
  state: string | undefined;
  pid: number | undefined;
}

function testsOf(task: RunnerTask): RunnerTask[] {
  return task.type === 'test' ? [task] : task.tasks.flatMap(testsOf);
}

async function vitestOn(pool: ReturnType<typeof keptForks>) {
  return createVitest({ root, config, pool, watch: false, maxWorkers: 1 });
}

async function run(vitest: Vitest, file = 'pid.fixture.ts', name?: string): Promise<Ran[]> {
  vitest.state.filesMap.clear();
  const [project] = vitest.projects;
  assert.ok(project);
  const testNamePattern = name === undefined ? undefined : new RegExp(`${name}$`);
  await vitest.runTestSpecifications([
    project.createSpecification(`${root}${file}`, { testNamePattern }),
  ]);
  return vitest.state
    .getFiles()
    .flatMap(testsOf)
    .filter((ran) => ran.result !== undefined)
    .map((ran) => ({
      name: ran.name,
      state: ran.result?.state,
      pid: (ran.meta as { pid?: number }).pid,
    }));
}

async function pidOf(vitest: Vitest, file?: string) {
  const ran = await run(vitest, file);
  assert.ok(ran.length > 0, 'the run completed no test');
  const pids = new Set(ran.map(({ pid }) => pid));
  assert.equal(pids.size, 1);
  const [pid] = pids;
  assert.ok(pid !== undefined);
  return pid;
}

function isAlive(pid: number) {
  try {
    process.kill(pid, 0);
    return true;
  } catch {
    return false;
  }
}

async function exits(pid: number) {
  const deadline = Date.now() + exitLimit;
  while (isAlive(pid)) {
    assert.ok(Date.now() < deadline, `process ${String(pid)} is still running`);
    await new Promise((resolve) => setTimeout(resolve, 20));
  }
}

async function withVitest(
  pool: ReturnType<typeof keptForks>,
  body: (vitest: Vitest) => Promise<void>,
) {
  const vitest = await vitestOn(pool);
  try {
    await body(vitest);
  } finally {
    await vitest.close();
    await pool.close();
  }
}

void test('runs one run after another on the same fork', async () => {
  await withVitest(keptForks(), async (vitest) => {
    const pids = [await pidOf(vitest), await pidOf(vitest), await pidOf(vitest)];

    assert.equal(new Set(pids).size, 1);
    assert.notEqual(pids[0], process.pid);
  });
});

void test('selects a test inside a describe by its name on a kept fork', async () => {
  await withVitest(keptForks(), async (vitest) => {
    await run(vitest);

    const ran = await run(vitest, 'pid.fixture.ts', 'nested > beta');

    assert.deepEqual(
      ran.map(({ name, state }) => [name, state]),
      [['beta', 'pass']],
    );
  });
});

void test('starts a fresh fork after a run whose heap passed the limit, and that run completes its tests', async () => {
  await withVitest(keptForks(0), async (vitest) => {
    const pids = [await pidOf(vitest), await pidOf(vitest), await pidOf(vitest)];

    assert.equal(new Set(pids).size, 3);
    for (const pid of pids) await exits(pid);
  });
});

void test('starts a fresh fork for a file in another environment', async () => {
  await withVitest(keptForks(), async (vitest) => {
    const node = await pidOf(vitest);

    const jsdom = await pidOf(vitest, 'jsdom.fixture.ts');

    assert.notEqual(jsdom, node);
    await exits(node);
  });
});

void test('stops the kept fork on close, and the next run starts a fresh one', async () => {
  const pool = keptForks();
  await withVitest(pool, async (vitest) => {
    const first = await pidOf(vitest);

    await pool.close();

    assert.equal(isAlive(first), false);
    assert.notEqual(await pidOf(vitest), first);
  });
});

void test('leaves no fork behind when the process holding it is killed', async () => {
  const holder = spawn(
    process.execPath,
    [fileURLToPath(new URL('./fixtures/hold-fork.ts', import.meta.url))],
    { stdio: ['ignore', 'pipe', 'inherit'] },
  );
  const [line] = (await once(holder.stdout, 'data')) as [Buffer];
  const pid = Number(line.toString().trim());
  assert.ok(isAlive(pid));

  holder.kill('SIGKILL');

  await exits(pid);
});

void test('runs a dry run, then stops its fork', async () => {
  const pool = keptForks();
  await withVitest(pool, async (vitest) => {
    const dry = await pool.dryRun(() => pidOf(vitest));

    assert.equal(isAlive(dry), false);
    assert.notEqual(await pidOf(vitest), dry);
  });
});

void test('runs a mutant that reloads the environment on a fresh fork, and the run after it on another', async () => {
  const pool = keptForks();
  await withVitest(pool, async (vitest) => {
    const before = await pidOf(vitest);
    let reloaded = 0;

    await pool.mutantRun(
      async () => {
        reloaded = await pidOf(vitest);
        return { status: 'complete', tests: [reloaded] };
      },
      { reloadEnvironment: true },
    );
    const after = await pidOf(vitest);

    assert.equal(new Set([before, reloaded, after]).size, 3);
  });
});

void test('keeps the fork for a mutant that needs no reload', async () => {
  const pool = keptForks();
  await withVitest(pool, async (vitest) => {
    const before = await pidOf(vitest);
    let during = 0;

    await pool.mutantRun(
      async () => {
        during = await pidOf(vitest);
        return { status: 'complete', tests: [during] };
      },
      { reloadEnvironment: false, testFilter: ['pid.fixture.ts#alpha'] },
    );

    assert.equal(during, before);
  });
});

void test('runs a filtered mutant run that completed no test again on a fresh fork', async () => {
  const pool = keptForks();
  await withVitest(pool, async (vitest) => {
    const pids: number[] = [];

    const result = await pool.mutantRun(
      async () => {
        pids.push(await pidOf(vitest));
        return { status: 'complete', tests: pids.length === 1 ? [] : pids };
      },
      { reloadEnvironment: false, testFilter: ['pid.fixture.ts#alpha'] },
    );

    assert.equal(pids.length, 2);
    assert.notEqual(pids[0], pids[1]);
    assert.deepEqual(result, { status: 'complete', tests: pids });
  });
});

void test('returns an unfiltered mutant run that completed no test as it is', async () => {
  const pool = keptForks();
  let runs = 0;

  const result = await pool.mutantRun(
    () => {
      runs++;
      return Promise.resolve({ status: 'complete', tests: [] });
    },
    { reloadEnvironment: false },
  );

  assert.equal(runs, 1);
  assert.deepEqual(result, { status: 'complete', tests: [] });
});

void test('returns a filtered mutant run that did not complete as it is', async () => {
  const pool = keptForks();
  let runs = 0;

  const result = await pool.mutantRun(
    () => {
      runs++;
      return Promise.resolve({ status: 'error' });
    },
    { reloadEnvironment: false, testFilter: ['pid.fixture.ts#alpha'] },
  );

  assert.equal(runs, 1);
  assert.deepEqual(result, { status: 'error' });
});
