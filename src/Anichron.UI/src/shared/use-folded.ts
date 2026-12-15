import { useState } from 'react';

export interface FoldedOptions {
  first?: number;
  size: number;
  expanded?: boolean;
  onExpand?: () => void;
  onCollapse?: () => void;
}

export function useFolded({ first = 4, size, expanded, onExpand, onCollapse }: FoldedOptions) {
  const [own, setOwn] = useState(false);
  const open = expanded ?? own;
  return {
    open,
    folds: size > first,
    shown: <T>(items: readonly T[]) => (open ? items : items.slice(0, first)),
    toggle: () => {
      setOwn(!open);
      (open ? onCollapse : onExpand)?.();
    },
  };
}
