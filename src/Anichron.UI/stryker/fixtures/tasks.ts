import { threadId } from 'node:worker_threads';
import type { RunnerTask } from 'vitest';

export function recordWorker(task: RunnerTask) {
  Object.assign(task.meta, { worker: `${String(process.pid)}:${String(threadId)}` });
}

export function recordedWorker(task: RunnerTask) {
  return (task.meta as { worker?: string }).worker;
}

export function testsOf(task: RunnerTask): RunnerTask[] {
  return task.type === 'test' ? [task] : task.tasks.flatMap(testsOf);
}
