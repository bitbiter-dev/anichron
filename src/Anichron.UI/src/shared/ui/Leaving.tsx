import { AnimatePresence, domMax, LayoutGroup, LazyMotion, m, useIsPresent } from 'motion/react';
import type { ReactNode } from 'react';
import { ReturnsContext, useEntering, useOuterReturns } from '../leaving';
import { motionTiming } from './motion-timing';

export function Leaving({ children }: { children: ReactNode }) {
  const { returns, outer } = useOuterReturns();
  const presence = <AnimatePresence initial={false}>{children}</AnimatePresence>;
  if (!outer) return presence;
  return (
    <ReturnsContext value={returns}>
      <LazyMotion features={domMax} strict>
        <LayoutGroup>{presence}</LayoutGroup>
      </LazyMotion>
    </ReturnsContext>
  );
}

const shrunk = { opacity: 0, scale: 0.6 };

function moving(initial: typeof shrunk | false, present: boolean) {
  const timing = motionTiming();
  const reflow = { duration: timing.seconds('duration-base'), ease: timing.bezier('ease-sheet') };
  return {
    layout: 'position' as const,
    initial,
    animate: { opacity: 1, scale: 1, transition: { ...reflow, delay: reflow.duration } },
    exit: {
      ...shrunk,
      transition: {
        duration: timing.seconds('duration-shrink'),
        ease: timing.bezier('ease-shrink'),
      },
    },
    transition: { layout: reflow },
    inert: !present,
  };
}

export function LeavingItem({ id, children }: { id: string; children: ReactNode }) {
  const present = useIsPresent();
  return <m.li {...moving(useEntering(id, shrunk, present), present)}>{children}</m.li>;
}

interface LeavingSectionProps {
  id: string;
  labelledBy: string;
  className: string;
  children: ReactNode;
}

export function LeavingSection({ id, labelledBy, className, children }: LeavingSectionProps) {
  const present = useIsPresent();
  return (
    <m.section
      {...moving(useEntering(id, shrunk, present), present)}
      aria-labelledby={labelledBy}
      className={className}
    >
      {children}
    </m.section>
  );
}
