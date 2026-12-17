import { AnimatePresence, domMax, LayoutGroup, LazyMotion, m } from 'motion/react';
import type { ReactNode } from 'react';
import { ReturnsContext, useLeavingMotion, useOuterReturns } from '../leaving';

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

export function LeavingItem({ id, children }: { id: string; children: ReactNode }) {
  return <m.li {...useLeavingMotion(id)}>{children}</m.li>;
}

interface LeavingSectionProps {
  id: string;
  labelledBy: string;
  className: string;
  children: ReactNode;
}

export function LeavingSection({ id, labelledBy, className, children }: LeavingSectionProps) {
  return (
    <m.section {...useLeavingMotion(id)} aria-labelledby={labelledBy} className={className}>
      {children}
    </m.section>
  );
}
