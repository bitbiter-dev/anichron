import type { ReactNode } from 'react';
import { PinnedContext, type PinTarget } from '../shared/ui/pinned';

export function Pinned({ children, ...pinned }: PinTarget & { children: ReactNode }) {
  return <PinnedContext value={pinned}>{children}</PinnedContext>;
}
