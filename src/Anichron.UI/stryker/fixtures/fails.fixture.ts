import { test } from 'vitest';

test('fails', () => {
  throw new Error('fails on purpose');
});

test('after the failure', ({ task }) => {
  Object.assign(task.meta, { pid: process.pid });
});
