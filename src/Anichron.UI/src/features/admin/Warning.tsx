import { TriangleAlert } from 'lucide-react';
import type { ReactNode } from 'react';
import { tv } from '../../shared/ui/tv';

const warningStyles = tv({ base: 'flex gap-1 text-small text-danger' });

export function Warning({ className, children }: { className?: string; children: ReactNode }) {
  return (
    <p className={warningStyles({ class: className })}>
      <TriangleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
      {children}
    </p>
  );
}
