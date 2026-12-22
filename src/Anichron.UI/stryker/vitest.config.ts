import { defineConfig } from 'vitest/config';
import base from '../vite.config.ts';
import { keptThreads } from './kept-threads.ts';

export default defineConfig({
  ...base,
  test: {
    ...base.test,
    setupFiles: [...[base.test?.setupFiles ?? []].flat(), './stryker/setup.ts'],
    pool: keptThreads(),
    runner: './stryker/bail-runner.ts',
  },
});
