import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vitest/config';
import { keptThreads } from '../kept-threads.ts';

export default defineConfig({
  root: fileURLToPath(new URL('.', import.meta.url)),
  test: {
    include: ['*.fixture.ts'],
    environment: 'node',
    isolate: false,
    pool: keptThreads(),
    runner: '../bail-runner.ts',
    sequence: { shuffle: false },
    reporters: [],
  },
});
