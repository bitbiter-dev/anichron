import { test } from 'vitest';
import { recordWorker } from './tasks.ts';

test('fails', () => {
  throw new Error('fails on purpose');
});

test('after the failure', ({ task }) => {
  recordWorker(task);
});
