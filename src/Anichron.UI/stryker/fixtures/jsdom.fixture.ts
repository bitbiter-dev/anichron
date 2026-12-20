// @vitest-environment jsdom
import { test } from 'vitest';

test('gamma', ({ task }) => {
  Object.assign(task.meta, { pid: process.pid });
});
