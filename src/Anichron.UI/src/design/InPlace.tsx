import { type ReactNode, useState } from 'react';
import { UNSAFE_PortalProvider } from 'react-aria/PortalProvider';

export function InPlace({ className, children }: { className: string; children: ReactNode }) {
  const [box, setBox] = useState<HTMLElement | null>(null);
  return (
    <div ref={setBox} className={`relative w-full transform-gpu ${className}`}>
      {box && <UNSAFE_PortalProvider getContainer={() => box}>{children}</UNSAFE_PortalProvider>}
    </div>
  );
}
