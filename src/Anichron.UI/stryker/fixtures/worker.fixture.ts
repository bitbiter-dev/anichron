import { threadId } from 'node:worker_threads';
import { describe, test } from 'vitest';

test('alpha', ({ task }) => {
  Object.assign(task.meta, { worker: `${String(process.pid)}:${String(threadId)}` });
});

describe('nested', () => {
  test('beta', ({ task }) => {
    Object.assign(task.meta, { worker: `${String(process.pid)}:${String(threadId)}` });
  });
});
