import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import {
  ThreadsPoolWorker,
  createVitest,
  type PoolOptions,
  type Vitest,
  type WorkerRequest,
} from 'vitest/node';
import { keptThreads } from './kept-threads.ts';
import { testsOf, recordedWorker } from './fixtures/tasks.ts';

const root = fileURLToPath(new URL('./fixtures/', import.meta.url));
const config = `${root}vitest.config.ts`;
const stopLimit = 30_000;

interface Ran {
  name: string;
  state: string | undefined;
  worker: string | undefined;
}

function counted(limit?: number, { stopsLate = false } = {}) {
  const workers = { started: 0, stopped: 0 };
  let late: (() => void)[] = [];
  let holding = stopsLate;
  const releaseHeld = () => {
    for (const stop of late) stop();
    late = [];
  };
  const stopHolding = () => {
    holding = false;
    releaseHeld();
  };
  class Counted extends ThreadsPoolWorker {
    #stopSent = false;
    #onError: ((error: Error) => void)[] = [];

    override on(event: string, callback: (...args: unknown[]) => void) {
      if (event === 'error') this.#onError.push(callback);
      super.on(event, callback);
    }

    override send(message: WorkerRequest) {
      if (this.#stopSent) {
        for (const callback of this.#onError) callback(new Error(`${message.type} after stop`));
        return;
      }
      this.#stopSent = message.type === 'stop';
      super.send(message);
    }

    override async start() {
      workers.started++;
      releaseHeld();
      await super.start();
    }

    override async stop() {
      workers.stopped++;
      if (holding) await new Promise<void>((resolve) => late.push(resolve));
      await super.stop();
    }
  }
  const pool = keptThreads(limit, (options: PoolOptions) => new Counted(options));
  return { pool, workers, stopHolding };
}

async function run(vitest: Vitest, file = 'worker.fixture.ts', name?: string): Promise<Ran[]> {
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
      worker: recordedWorker(ran),
    }));
}

async function workerOf(vitest: Vitest, file?: string) {
  const ran = await run(vitest, file);
  assert.ok(ran.length > 0, 'the run completed no test');
  const workers = new Set(ran.map(({ worker }) => worker));
  assert.equal(workers.size, 1);
  const [worker] = workers;
  assert.ok(worker !== undefined);
  return worker;
}

async function withVitest(
  pool: ReturnType<typeof keptThreads>,
  body: (vitest: Vitest) => Promise<void>,
  beforeClose: () => void = () => undefined,
) {
  const vitest = await createVitest({ root, config, pool, watch: false, maxWorkers: 1 });
  try {
    await body(vitest);
  } finally {
    beforeClose();
    await vitest.close();
    await pool.close();
  }
}

void test('runs one run after another on the same worker', async () => {
  const { pool, workers } = counted();
  await withVitest(pool, async (vitest) => {
    const ran = [await workerOf(vitest), await workerOf(vitest), await workerOf(vitest)];

    assert.equal(new Set(ran).size, 1);
    assert.deepEqual(workers, { started: 1, stopped: 0 });
  });
});

void test('selects a test inside a describe by its name on a kept worker', async () => {
  await withVitest(keptThreads(), async (vitest) => {
    await run(vitest);

    const ran = await run(vitest, 'worker.fixture.ts', 'nested > beta');

    assert.deepEqual(
      ran.map(({ name, state }) => [name, state]),
      [['beta', 'pass']],
    );
  });
});

void test('stops a worker whose heap passed the limit, and the next run completes its tests on a fresh one', async () => {
  const { pool, workers } = counted(0);
  await withVitest(pool, async (vitest) => {
    const ran = [await workerOf(vitest), await workerOf(vitest), await workerOf(vitest)];
    await vitest.close();

    assert.equal(new Set(ran).size, 3);
    assert.deepEqual(workers, { started: 3, stopped: 3 });
  });
});

void test(
  'runs the next run on a fresh worker while the one past the limit is still stopping',
  { timeout: stopLimit },
  async () => {
    const { pool, stopHolding } = counted(0, { stopsLate: true });
    await withVitest(
      pool,
      async (vitest) => {
        const ran = [await workerOf(vitest), await workerOf(vitest), await workerOf(vitest)];

        assert.equal(new Set(ran).size, 3);
      },
      stopHolding,
    );
  },
);

void test('starts a fresh worker for a file in another environment, and stops the kept one', async () => {
  const { pool, workers } = counted();
  await withVitest(pool, async (vitest) => {
    const node = await workerOf(vitest);

    const jsdom = await workerOf(vitest, 'jsdom.fixture.ts');

    assert.notEqual(jsdom, node);
    assert.deepEqual(workers, { started: 2, stopped: 1 });
  });
});

void test('stops the kept worker on close, and the next run starts a fresh one', async () => {
  const { pool, workers } = counted();
  await withVitest(pool, async (vitest) => {
    const first = await workerOf(vitest);

    await pool.close();

    assert.deepEqual(workers, { started: 1, stopped: 1 });
    assert.notEqual(await workerOf(vitest), first);
  });
});

void test('runs a dry run, then stops its worker', async () => {
  const { pool, workers } = counted();
  await withVitest(pool, async (vitest) => {
    const dry = await pool.dryRun(() => workerOf(vitest));

    assert.deepEqual(workers, { started: 1, stopped: 1 });
    assert.notEqual(await workerOf(vitest), dry);
  });
});

void test('runs a mutant that reloads the environment on a fresh worker, and the run after it on another', async () => {
  const { pool, workers } = counted();
  await withVitest(pool, async (vitest) => {
    const before = await workerOf(vitest);
    let reloaded = '';

    await pool.mutantRun(
      async () => {
        reloaded = await workerOf(vitest);
        return { status: 'complete', tests: [reloaded] };
      },
      { reloadEnvironment: true },
    );
    const after = await workerOf(vitest);

    assert.equal(new Set([before, reloaded, after]).size, 3);
    assert.deepEqual(workers, { started: 3, stopped: 2 });
  });
});

void test('keeps the worker for a mutant that needs no reload', async () => {
  const pool = keptThreads();
  await withVitest(pool, async (vitest) => {
    const before = await workerOf(vitest);
    let during = '';

    await pool.mutantRun(
      async () => {
        during = await workerOf(vitest);
        return { status: 'complete', tests: [during] };
      },
      { reloadEnvironment: false, testFilter: ['worker.fixture.ts#alpha'] },
    );

    assert.equal(during, before);
  });
});

void test('runs a filtered mutant run that completed no test again on a fresh worker', async () => {
  const pool = keptThreads();
  await withVitest(pool, async (vitest) => {
    const ran: string[] = [];

    const result = await pool.mutantRun(
      async () => {
        ran.push(await workerOf(vitest));
        return { status: 'complete', tests: ran.length === 1 ? [] : ran };
      },
      { reloadEnvironment: false, testFilter: ['worker.fixture.ts#alpha'] },
    );

    assert.equal(ran.length, 2);
    assert.notEqual(ran[0], ran[1]);
    assert.deepEqual(result, { status: 'complete', tests: ran });
  });
});

void test('returns an unfiltered mutant run that completed no test as it is', async () => {
  const pool = keptThreads();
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
  const pool = keptThreads();
  let runs = 0;

  const result = await pool.mutantRun(
    () => {
      runs++;
      return Promise.resolve({ status: 'error' });
    },
    { reloadEnvironment: false, testFilter: ['worker.fixture.ts#alpha'] },
  );

  assert.equal(runs, 1);
  assert.deepEqual(result, { status: 'error' });
});

void test('runs a mutant whose tests failed only by an unhandled error again on a fresh worker, and returns that run', async () => {
  const pool = keptThreads();
  await withVitest(pool, async (vitest) => {
    const ran: string[] = [];

    const result = await pool.mutantRun(
      async () => {
        ran.push(await workerOf(vitest));
        return ran.length === 1
          ? { status: 'complete', tests: ran, failedOnlyByUnhandledErrors: true }
          : { status: 'complete', tests: ran };
      },
      { reloadEnvironment: false, testFilter: ['worker.fixture.ts#alpha'] },
    );

    assert.equal(ran.length, 2);
    assert.notEqual(ran[0], ran[1]);
    assert.deepEqual(result, { status: 'complete', tests: ran });
  });
});

void test('returns a mutant run on a fresh worker whose tests failed only by an unhandled error as it is', async () => {
  const pool = keptThreads();
  let runs = 0;
  const failed = { status: 'complete', tests: ['alpha'], failedOnlyByUnhandledErrors: true };

  const result = await pool.mutantRun(
    () => {
      runs++;
      return Promise.resolve(failed);
    },
    { reloadEnvironment: true },
  );

  assert.equal(runs, 1);
  assert.equal(result, failed);
});
