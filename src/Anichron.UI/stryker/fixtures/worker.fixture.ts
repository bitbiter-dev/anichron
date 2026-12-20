import { describe, test } from 'vitest';
import { recordWorker } from './tasks.ts';

test('alpha', ({ task }) => {
  recordWorker(task);
});

describe('nested', () => {
  test('beta', ({ task }) => {
    recordWorker(task);
  });
});
