import { type MemoryActionsProps, useMemoryActions } from './use-memory-actions';

export function MemoryActions(props: MemoryActionsProps) {
  return <>{useMemoryActions(props)}</>;
}
