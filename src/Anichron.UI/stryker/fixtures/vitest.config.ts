import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vitest/config';
import { keptForks } from '../kept-forks.ts';

export default defineConfig({
  root: fileURLToPath(new URL('.', import.meta.url)),
  test: {
    include: ['*.fixture.ts'],
    environment: 'node',
    isolate: false,
    pool: keptForks(),
    runner: '../bail-runner.ts',
    sequence: { shuffle: false },
    reporters: [],
  },
});
