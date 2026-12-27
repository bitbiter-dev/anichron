import { defineConfig } from 'vitest/config';
import base from '../vite.config.ts';
import { keptThreads } from './kept-threads.ts';

const seed = process.env.ANICHRON_SHUFFLE_SEED;

export default defineConfig({
  ...base,
  test: {
    ...base.test,
    setupFiles: [...[base.test?.setupFiles ?? []].flat(), './stryker/setup.ts'],
    sequence: { ...base.test?.sequence, ...(seed === undefined ? {} : { seed: Number(seed) }) },
    pool: keptThreads(),
    runner: './stryker/bail-runner.ts',
  },
});
