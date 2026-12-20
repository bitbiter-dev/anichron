import { isDeepStrictEqual } from 'node:util';
import {
  ForksPoolWorker,
  type PoolOptions,
  type PoolRunnerInitializer,
  type PoolWorker,
  type WorkerRequest,
} from 'vitest/node';

export const heapLimit = 1536 * 1024 * 1024;

type Listener = (...args: unknown[]) => void;

interface Fork {
  readonly worker: ForksPoolWorker;
  readonly environment: PoolOptions['environment'];
  readonly exited: Promise<void>;
  started: boolean;
  recycle: boolean;
  attached: number;
}

interface RunResult {
  status: string;
  tests?: readonly unknown[];
}

export interface MutantRunOptions {
  reloadEnvironment: boolean;
  testFilter?: readonly string[];
}

class Forks {
  #kept: Fork | undefined;
  readonly #limit: number;

  constructor(limit: number) {
    this.#limit = limit;
  }

  async attach(options: PoolOptions) {
    const kept = this.#kept;
    if (kept && isDeepStrictEqual(kept.environment, options.environment)) {
      kept.attached++;
      return kept;
    }
    await this.close();
    const fork = await this.#fork(options);
    this.#kept = fork;
    return fork;
  }

  isKept(fork: Fork) {
    return fork === this.#kept && !fork.recycle;
  }

  release(fork: Fork) {
    if (fork === this.#kept) this.#kept = undefined;
  }

  async detach(fork: Fork, stopping: boolean) {
    fork.attached--;
    if (stopping || (fork.attached === 0 && fork !== this.#kept)) await fork.worker.stop();
  }

  async close() {
    const fork = this.#kept;
    this.#kept = undefined;
    if (!fork) return;
    if (fork.attached === 0) await fork.worker.stop();
    else await fork.exited;
  }

  async #fork(options: PoolOptions): Promise<Fork> {
    const worker = new ForksPoolWorker(options);
    await worker.start();
    const fork: Fork = {
      worker,
      environment: options.environment,
      exited: new Promise((resolve) => {
        worker.on('exit', () => {
          this.release(fork);
          resolve();
        });
      }),
      started: false,
      recycle: false,
      attached: 1,
    };
    worker.on('message', (message: { type?: string; usedMemory?: number }) => {
      if (message.type === 'testfileFinished' && (message.usedMemory ?? 0) > this.#limit) {
        fork.recycle = true;
      }
    });
    return fork;
  }
}

class KeptWorker implements PoolWorker {
  readonly name: string;
  readonly reportMemory = true;
  readonly #forks: Forks;
  readonly #options: PoolOptions;
  #fork: Fork | undefined;
  #stopping = false;
  #listeners: [string, Listener][] = [];

  constructor(name: string, forks: Forks, options: PoolOptions) {
    this.name = name;
    this.#forks = forks;
    this.#options = options;
  }

  get cacheFs() {
    return true;
  }

  get #attached() {
    if (!this.#fork) throw new Error('kept-forks: a worker was used before it started');
    return this.#fork;
  }

  async start() {
    this.#fork = await this.#forks.attach(this.#options);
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
    const fork = this.#attached;
    if (message.type === 'start' && fork.started) {
      this.#answer('started');
      return;
    }
    if (message.type === 'stop' && this.#forks.isKept(fork)) {
      this.#answer('stopped');
      return;
    }
    if (message.type === 'start') fork.started = true;
    if (message.type === 'stop') {
      this.#forks.release(fork);
      this.#stopping = true;
    }
    fork.worker.send(message);
  }

  deserialize(data: unknown) {
    return this.#attached.worker.deserialize(data);
  }

  async stop() {
    const fork = this.#fork;
    if (!fork) return;
    for (const [event, callback] of this.#listeners) fork.worker.off(event, callback);
    this.#listeners = [];
    await this.#forks.detach(fork, this.#stopping);
  }

  #answer(type: 'started' | 'stopped') {
    const response = { type, __vitest_worker_response__: true };
    const listeners = this.#listeners.filter(([event]) => event === 'message');
    setImmediate(() => {
      for (const [, callback] of listeners) callback(response);
    });
  }
}

export function keptForks(limit = heapLimit) {
  const forks = new Forks(limit);
  const name = 'kept-forks';
  const recycleAfter = async <T>(result: Promise<T>) => {
    try {
      return await result;
    } finally {
      await forks.close();
    }
  };
  return {
    name,
    createPoolWorker: (options: PoolOptions) => new KeptWorker(name, forks, options),
    close: () => forks.close(),
    dryRun: <T>(run: () => Promise<T>) => recycleAfter(run()),
    async mutantRun<T extends RunResult>(run: () => Promise<T>, options: MutantRunOptions) {
      if (options.reloadEnvironment) {
        await forks.close();
        return recycleAfter(run());
      }
      const result = await run();
      if (result.status !== 'complete' || (result.tests?.length ?? 0) > 0) return result;
      if ((options.testFilter?.length ?? 0) === 0) return result;
      await forks.close();
      return run();
    },
  } satisfies PoolRunnerInitializer & Record<string, unknown>;
}
