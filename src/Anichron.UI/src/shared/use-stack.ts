import { useState } from 'react';
import { reducesMotion } from './reduced-motion';
import { motionTiming } from './ui/motion-timing';

export interface StackOptions {
  size: number;
  top?: unknown;
  expanded: boolean;
  onExpand: () => void;
  onCollapse: () => void;
}

export type StackMode = 'list' | 'stacked' | 'expanded';

function modeOf({ size, top, expanded }: StackOptions): StackMode {
  if (size < 2 || top === undefined) return 'list';
  return expanded ? 'expanded' : 'stacked';
}

function fanOutOf() {
  const shown = { opacity: 1, y: 0 };
  return reducesMotion()
    ? { initial: false as const, animate: shown }
    : {
        initial: { opacity: 0, y: -24 },
        animate: shown,
        transition: { duration: motionTiming().seconds('duration-base') },
      };
}

type Press = 'expand' | 'collapse';

function createFocus() {
  let pressed: Press | undefined;
  const after = (press: Press) => (element: HTMLElement | null) => {
    if (!element || pressed !== press) return;
    pressed = undefined;
    element.focus();
  };
  return {
    press: (press: Press) => {
      pressed = press;
    },
    showLess: after('expand'),
    stack: after('collapse'),
  };
}

export function useStack(options: StackOptions) {
  const [focus] = useState(createFocus);
  return {
    mode: modeOf(options),
    more: options.size - 1,
    showLessRef: focus.showLess,
    stackRef: focus.stack,
    fanOut: fanOutOf(),
    expand: () => {
      focus.press('expand');
      options.onExpand();
    },
    collapse: () => {
      focus.press('collapse');
      options.onCollapse();
    },
  };
}

export type StackScreen = ReturnType<typeof useStack>;
