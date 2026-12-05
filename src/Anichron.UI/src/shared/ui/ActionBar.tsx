import type { ReactNode } from 'react';

export function ActionBar({ children }: { children: ReactNode }) {
  return (
    <>
      <div aria-hidden className="h-[calc(var(--pill-height)+var(--floating-gap))] shrink-0" />
      <div
        data-floating="page"
        className="pointer-events-none fixed inset-x-4 above-bottom-bar z-10 flex justify-center *:pointer-events-auto"
      >
        {children}
      </div>
    </>
  );
}
