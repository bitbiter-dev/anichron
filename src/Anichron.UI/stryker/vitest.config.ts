import { defineConfig } from 'vitest/config';
import base from '../vite.config.ts';
import { keptForks } from './kept-forks.ts';

export default defineConfig({
  ...base,
  test: { ...base.test, pool: keptForks(), runner: './stryker/bail-runner.ts' },
});
