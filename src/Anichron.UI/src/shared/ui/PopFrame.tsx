import type { CSSProperties } from 'react';

interface PopFrameProps {
  play: (frame: HTMLDivElement) => () => void;
  src: string | null;
  style?: CSSProperties;
  className?: string;
}

export function PopFrame({ play, src, style, className = '' }: PopFrameProps) {
  return (
    <div
      ref={play}
      aria-hidden
      data-pop
      style={style}
      className={`pointer-events-none absolute overflow-hidden bg-player ${className}`}
    >
      <div className="absolute top-1/2 left-1/2 -translate-1/2">
        {src && <img src={src} alt="" className="block size-full" />}
      </div>
    </div>
  );
}
