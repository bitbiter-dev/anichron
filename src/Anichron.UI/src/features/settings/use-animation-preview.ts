import { useState } from 'react';
import type { Effect } from '../../shared/animations';
import { useCount } from '../../shared/use-count';

interface Preview {
  played: number;
  leaving: number | null;
  reactions: { plays: boolean } | null;
}

export function frameOf(played: number) {
  return played % 2;
}

export function yearLabelOf(frame: number) {
  return frame ? 'settings.animations.yearB' : 'settings.animations.yearA';
}

export function useAnimationPreview() {
  const [preview, setPreview] = useState<Preview>({ played: 0, leaving: null, reactions: null });
  const samples = useCount();
  const [slid] = useState(() => () => {
    setPreview((last) => ({ ...last, leaving: null }));
  });
  return {
    frame: frameOf(preview.played),
    leaving:
      preview.leaving === null
        ? null
        : { key: String(preview.leaving), frame: frameOf(preview.leaving) },
    reactions: preview.reactions && { ...preview.reactions, key: samples.count },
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
          samples.next();
          setPreview((last) => ({ ...last, reactions: { plays } }));
        },
      };
      players[effect]();
    },
    slid,
  };
}
