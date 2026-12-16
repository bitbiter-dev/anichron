import { useState } from 'react';

export interface FoldedOptions {
  first?: number;
  size: number;
  empty?: boolean | undefined;
  expanded?: boolean;
  onExpand?: () => void;
  onCollapse?: () => void;
}

export function useFolded({
  first = 4,
  size,
  empty,
  expanded,
  onExpand,
  onCollapse,
}: FoldedOptions) {
  const [own, setOwn] = useState(false);
  const open = expanded ?? own;
  const folds = size > first;
  const whole = open || !folds;
  return {
    open,
    empty: empty ?? size === 0,
    folds,
    whole,
    shown: <T>(items: readonly T[]) => (whole ? items : items.slice(0, first)),
    toggle: () => {
      setOwn(!open);
      (open ? onCollapse : onExpand)?.();
    },
  };
}
