import { type ReactNode, useState } from 'react';
import { createPush, type Direction, fadeOut } from './shove';

interface Leaving {
  key: string;
  direction: Direction;
  frame: ReactNode;
  bar: ReactNode;
}

interface PushProps {
  leaving: Leaving | null;
  done: () => void;
  children: ReactNode;
}

export function Push({ leaving, done, children }: PushProps) {
  const [push] = useState(() => createPush(done));
  return (
    <div className="@container absolute inset-0 overflow-hidden">
      <div className="absolute inset-0">
        {leaving && (
          <div
            key={leaving.key}
            ref={push}
            inert
            aria-hidden
            data-direction={leaving.direction}
            className="absolute inset-0 data-[direction=back]:translate-x-full data-[direction=forward]:-translate-x-full"
          >
            {leaving.frame}
          </div>
        )}
        {children}
      </div>
      {leaving && (
        <div
          key={leaving.key}
          ref={fadeOut}
          inert
          aria-hidden
          className="pointer-events-none absolute inset-0"
        >
          {leaving.bar}
        </div>
      )}
    </div>
  );
}
