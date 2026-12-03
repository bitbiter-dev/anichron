import type { ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { type TopBarSide, useTopBarSlot } from '../top-bar';

interface TopBarSlotProps {
  side: TopBarSide;
  children: ReactNode;
}

export function TopBarSlot({ side, children }: TopBarSlotProps) {
  const slot = useTopBarSlot(side);
  return slot && createPortal(children, slot);
}
