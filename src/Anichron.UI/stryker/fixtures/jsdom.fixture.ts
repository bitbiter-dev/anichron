// @vitest-environment jsdom
import { test } from 'vitest';
import { recordWorker } from './tasks.ts';

test('gamma', ({ task }) => {
  recordWorker(task);
});
