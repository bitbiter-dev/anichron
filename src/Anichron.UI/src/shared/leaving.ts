import { useIsPresent } from 'motion/react';
import { createContext, useContext, useState } from 'react';
import { motionTiming } from './ui/motion-timing';

export interface Returns {
  left: (id: string) => void;
  returning: (id: string) => boolean;
}

export function createReturns(): Returns {
  const gone = new Set<string>();
  return {
    left: (id) => {
      gone.add(id);
    },
    returning: (id) => gone.has(id),
  };
}

const outside = createReturns();

export const ReturnsContext = createContext<Returns>(outside);

export function useOuterReturns() {
  const parent = useContext(ReturnsContext);
  const [own] = useState(createReturns);
  const outer = parent === outside;
  return { returns: outer ? own : parent, outer };
}

export function useReturning(id: string, present: boolean) {
  const returns = useContext(ReturnsContext);
  const [returning] = useState(() => returns.returning(id));
  if (!present) returns.left(id);
  return returning;
}

function shrunk() {
  return { opacity: 0, scale: 0.6 };
}

export function leavingMotion(returning: boolean, present: boolean) {
  const timing = motionTiming();
  const reflow = { duration: timing.seconds('duration-base'), ease: timing.bezier('ease-sheet') };
  return {
    layout: 'position' as const,
    initial: returning ? shrunk() : false,
    animate: { opacity: 1, scale: 1, transition: { ...reflow, delay: reflow.duration } },
    exit: {
      ...shrunk(),
      transition: {
        duration: timing.seconds('duration-shrink'),
        ease: timing.bezier('ease-shrink'),
      },
    },
    transition: { layout: reflow },
    inert: !present,
  };
}

export function useLeavingMotion(id: string) {
  const present = useIsPresent();
  return leavingMotion(useReturning(id, present), present);
}
