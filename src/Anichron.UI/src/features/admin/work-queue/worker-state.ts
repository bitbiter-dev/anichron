import type { Worker } from '../../../api/workers';

export type WorkerState = 'working' | 'idle' | 'offline';

export function workerStates(): WorkerState[] {
  return ['working', 'idle', 'offline'];
}

export function stateOf(worker: Worker): WorkerState {
  if (worker.current) return 'working';
  return worker.running ? 'idle' : 'offline';
}
