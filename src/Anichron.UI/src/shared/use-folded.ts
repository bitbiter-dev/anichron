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
  const folds = size > first;
  const whole = open || !folds;
  return {
    open,
    folds,
    whole,
    shown: <T>(items: readonly T[]) => (whole ? items : items.slice(0, first)),
    toggle: () => {
      setOwn(!open);
      (open ? onCollapse : onExpand)?.();
    },
  };
}
