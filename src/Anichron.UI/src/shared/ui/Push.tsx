import { type ReactNode, useState } from 'react';
import { createPush, type Direction } from './shove';

interface PushProps {
  direction: Direction | null;
  leaving: ReactNode;
  done: () => void;
  children: ReactNode;
}

export function Push({ direction, leaving, done, children }: PushProps) {
  const [push] = useState(() => createPush(done));
  return (
    <div className="absolute inset-0 overflow-hidden">
      <div className="absolute inset-0">
        {direction && (
          <div
            ref={push}
            inert
            aria-hidden
            data-direction={direction}
            className="absolute inset-0 data-[direction=back]:translate-x-full data-[direction=forward]:-translate-x-full"
          >
            {leaving}
          </div>
        )}
        {children}
      </div>
    </div>
  );
}
