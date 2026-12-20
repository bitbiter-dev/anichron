// @vitest-environment jsdom
import { threadId } from 'node:worker_threads';
import { test } from 'vitest';

test('gamma', ({ task }) => {
  Object.assign(task.meta, { worker: `${String(process.pid)}:${String(threadId)}` });
});
