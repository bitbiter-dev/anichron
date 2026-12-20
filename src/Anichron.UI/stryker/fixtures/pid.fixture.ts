import { describe, test } from 'vitest';

test('alpha', ({ task }) => {
  Object.assign(task.meta, { pid: process.pid });
});

describe('nested', () => {
  test('beta', ({ task }) => {
    Object.assign(task.meta, { pid: process.pid });
  });
});
