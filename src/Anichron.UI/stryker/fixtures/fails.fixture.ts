import { threadId } from 'node:worker_threads';
import { test } from 'vitest';

test('fails', () => {
  throw new Error('fails on purpose');
});

test('after the failure', ({ task }) => {
  Object.assign(task.meta, { worker: `${String(process.pid)}:${String(threadId)}` });
});
