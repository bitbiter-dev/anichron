import { AnimatePresence, domMax, LazyMotion, m } from 'motion/react';
import type { ReactNode } from 'react';
import { motionTiming } from './motion-timing';

export function Leaving({ children }: { children: ReactNode }) {
  return (
    <LazyMotion features={domMax} strict>
      <AnimatePresence initial={false} mode="popLayout">
        {children}
      </AnimatePresence>
    </LazyMotion>
  );
}

function shrinkingOut() {
  const timing = motionTiming();
  return {
    layout: 'position' as const,
    exit: { opacity: 0, scale: 0.6 },
    transition: {
      duration: timing.seconds('duration-shrink'),
      ease: timing.bezier('ease-shrink'),
      layout: { duration: timing.seconds('duration-base'), ease: timing.bezier('ease-sheet') },
    },
  };
}

export function LeavingItem({ children }: { children: ReactNode }) {
  return <m.li {...shrinkingOut()}>{children}</m.li>;
}

interface LeavingSectionProps {
  labelledBy: string;
  className: string;
  children: ReactNode;
}

export function LeavingSection({ labelledBy, className, children }: LeavingSectionProps) {
  return (
    <m.section {...shrinkingOut()} aria-labelledby={labelledBy} className={className}>
      {children}
    </m.section>
  );
}
