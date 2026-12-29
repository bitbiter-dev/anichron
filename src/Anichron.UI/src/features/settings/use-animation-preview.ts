import { useRef, useState } from 'react';
import type { Effect } from '../../shared/animations';

interface Reactions {
  key: number;
  plays: boolean;
}

interface Preview {
  played: number;
  leaving: number | null;
  reactions: Reactions | null;
}

export function frameOf(played: number) {
  return played % 2;
}

export function yearOf(frame: number) {
  return frame ? 'settings.animations.yearB' : 'settings.animations.yearA';
}

export function useAnimationPreview() {
  const [preview, setPreview] = useState<Preview>({ played: 0, leaving: null, reactions: null });
  const keys = useRef(0);
  const [slid] = useState(() => () => {
    setPreview((last) => ({ ...last, leaving: null }));
  });
  // Stryker disable next-line UpdateOperator
  const nextKey = () => ++keys.current;
  return {
    frame: frameOf(preview.played),
    leaving:
      preview.leaving === null
        ? null
        : { key: String(preview.leaving), frame: frameOf(preview.leaving) },
    reactions: preview.reactions,
    play: (effect: Effect, plays: boolean) => {
      const players: Record<Effect, () => void> = {
        yearChange: () => {
          setPreview(({ played }) => ({
            played: played + 1,
            leaving: plays ? played : null,
            reactions: null,
          }));
        },
        reactions: () => {
          const key = nextKey();
          setPreview((last) => ({ ...last, reactions: { key, plays } }));
        },
      };
      players[effect]();
    },
    slid,
  };
}
