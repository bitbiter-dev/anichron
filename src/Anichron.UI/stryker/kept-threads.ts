import { isDeepStrictEqual } from 'node:util';
import {
  ThreadsPoolWorker,
  type PoolOptions,
  type PoolRunnerInitializer,
  type PoolWorker,
  type WorkerRequest,
} from 'vitest/node';
import { unhandledErrors } from './unhandled-errors.ts';

const heapLimit = 1536 * 1024 * 1024;

type Listener = (...args: unknown[]) => void;

interface Kept {
  readonly worker: PoolWorker;
  readonly environment: PoolOptions['environment'];
  readonly exited: Promise<void>;
  started: boolean;
  recycle: boolean;
  attached: number;
}

interface RunResult {
  status: string;
  tests?: readonly unknown[];
  failedOnlyByUnhandledErrors?: boolean;
}

interface PolicyOptions {
  reloadEnvironment: boolean;
  testFilter?: readonly string[];
}

class KeptSlot {
  #kept: Kept | undefined;
  readonly #limit: number;
  readonly #create: (options: PoolOptions) => PoolWorker;

  constructor(limit: number, create: (options: PoolOptions) => PoolWorker) {
    this.#limit = limit;
    this.#create = create;
  }

  async attach(options: PoolOptions) {
    const kept = this.#kept;
    if (kept && isDeepStrictEqual(kept.environment, options.environment)) {
      kept.attached++;
      return kept;
    }
    await this.close();
    const started = await this.#start(options);
    this.#kept = started;
    return started;
  }

  isKept(kept: Kept) {
    return kept === this.#kept && !kept.recycle;
  }

  release(kept: Kept) {
    if (kept === this.#kept) this.#kept = undefined;
  }

  async detach(kept: Kept, stopping: boolean) {
    kept.attached--;
    if (stopping || (kept.attached === 0 && kept !== this.#kept)) await kept.worker.stop();
  }

  async close() {
    const kept = this.#kept;
    this.#kept = undefined;
    if (!kept) return;
    if (kept.attached === 0) await kept.worker.stop();
    else await kept.exited;
  }

  async #start(options: PoolOptions): Promise<Kept> {
    const worker = this.#create(options);
    await worker.start();
    const kept: Kept = {
      worker,
      environment: options.environment,
      exited: new Promise((resolve) => {
        worker.on('exit', () => {
          this.release(kept);
          resolve();
        });
      }),
      started: false,
      recycle: false,
      attached: 1,
    };
    worker.on('message', (message: { type?: string; usedMemory?: number }) => {
      if (message.type === 'testfileFinished' && (message.usedMemory ?? 0) > this.#limit) {
        kept.recycle = true;
      }
    });
    return kept;
  }
}

class KeptWorker implements PoolWorker {
  readonly name: string;
  readonly reportMemory = true;
  readonly #workers: KeptSlot;
  readonly #options: PoolOptions;
  #kept: Kept | undefined;
  #stopping = false;
  #listeners: [string, Listener][] = [];

  constructor(name: string, workers: KeptSlot, options: PoolOptions) {
    this.name = name;
    this.#workers = workers;
    this.#options = options;
  }

  get cacheFs() {
    return true;
  }

  get #attached() {
    if (!this.#kept) throw new Error('kept-threads: a worker was used before it started');
    return this.#kept;
  }

  async start() {
    this.#kept = await this.#workers.attach(this.#options);
  }

  on(event: string, callback: Listener) {
    this.#listeners.push([event, callback]);
    this.#attached.worker.on(event, callback);
  }

  off(event: string, callback: Listener) {
    this.#listeners = this.#listeners.filter(([e, c]) => e !== event || c !== callback);
    this.#attached.worker.off(event, callback);
  }

  send(message: WorkerRequest) {
    const kept = this.#attached;
    if (message.type === 'start' && kept.started) {
      this.#answer('started');
      return;
    }
    if (message.type === 'stop' && this.#workers.isKept(kept)) {
      this.#answer('stopped');
      return;
    }
    if (message.type === 'start') kept.started = true;
    if (message.type === 'stop') {
      this.#workers.release(kept);
      this.#stopping = true;
    }
    kept.worker.send(message);
  }

  deserialize(data: unknown) {
    return this.#attached.worker.deserialize(data);
  }

  async stop() {
    const kept = this.#kept;
    if (!kept) return;
    for (const [event, callback] of this.#listeners) kept.worker.off(event, callback);
    this.#listeners = [];
    await this.#workers.detach(kept, this.#stopping);
  }

  #answer(type: 'started' | 'stopped') {
    const response = { type, __vitest_worker_response__: true };
    const listeners = this.#listeners.filter(([event]) => event === 'message');
    setImmediate(() => {
      for (const [, callback] of listeners) callback(response);
    });
  }
}

function ranNothingFiltered(result: RunResult, options: PolicyOptions) {
  return (
    result.status === 'complete' &&
    (result.tests?.length ?? 0) === 0 &&
    (options.testFilter?.length ?? 0) > 0
  );
}

export function keptThreads(
  limit = heapLimit,
  create: (options: PoolOptions) => PoolWorker = (options) => new ThreadsPoolWorker(options),
) {
  const workers = new KeptSlot(limit, create);
  const name = 'kept-threads';
  const recycleAfter = async <T>(result: Promise<T>) => {
    try {
      return await result;
    } finally {
      await workers.close();
    }
  };
  return {
    name,
    createPoolWorker: (options: PoolOptions) => new KeptWorker(name, workers, options),
    close: () => workers.close(),
    unhandledErrors,
    dryRun: <T>(run: () => Promise<T>) => recycleAfter(run()),
    async mutantRun<T extends RunResult>(run: () => Promise<T>, options: PolicyOptions) {
      if (options.reloadEnvironment) {
        await workers.close();
        return recycleAfter(run());
      }
      const result = await run();
      if (!ranNothingFiltered(result, options) && result.failedOnlyByUnhandledErrors !== true)
        return result;
      await workers.close();
      return run();
    },
  } satisfies PoolRunnerInitializer & Record<string, unknown>;
}
