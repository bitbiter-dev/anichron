import type { ReactNode } from 'react';
import { type Pinned as Pin, PinnedContext } from '../shared/ui/pinned';

export function Pinned({ children, ...pinned }: Pin & { children: ReactNode }) {
  return <PinnedContext value={pinned}>{children}</PinnedContext>;
}
