import { describe, inject, test } from 'vitest';
import { recordWorker } from './tasks.ts';

type Namespace = Record<string, { activeMutant?: string } | undefined>;

describe('guarded', () => {
  test('fails under its mutant', ({ task }) => {
    recordWorker(task);
    const namespace = inject('globalNamespace' as never) as string;
    if ((globalThis as Namespace)[namespace]?.activeMutant === 'killed') throw new Error('mutant');
  });
});
