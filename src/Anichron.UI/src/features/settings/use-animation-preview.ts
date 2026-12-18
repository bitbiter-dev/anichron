import { useRef, useState } from 'react';
import { contained, cropped, type Frame, pictureOf, placedOf } from '../../shared/pop';
import { motionTiming } from '../../shared/ui/motion-timing';
import type { Effect } from '../../shared/animations';

type Opening =
  | { key: number; phase: 'pressing' | 'fading' }
  | { key: number; phase: 'popping'; frames: { from: Frame; to: Frame } };

interface Reactions {
  key: number;
  plays: boolean;
}

interface Preview {
  played: number;
  leaving: number | null;
  opening: Opening | null;
  reactions: Reactions | null;
}

export function frameOf(played: number) {
  return played % 2;
}

function framesIn(box: HTMLElement, thumbnail: HTMLElement) {
  const { x, y, width, height } = placedOf(box);
  const pressed = placedOf(thumbnail);
  const picture = pictureOf(thumbnail.querySelector('img'), pressed);
  return {
    from: cropped({ ...pressed, x: pressed.x - x, y: pressed.y - y }, picture),
    to: contained({ x: 0, y: 0, width, height, radius: 0 }, picture),
  };
}

export function useAnimationPreview() {
  const [preview, setPreview] = useState<Preview>({
    played: 0,
    leaving: null,
    opening: null,
    reactions: null,
  });
  const box = useRef<HTMLDivElement>(null);
  const thumbnail = useRef<HTMLSpanElement>(null);
  const keys = useRef(0);
  const [{ slid, pop }] = useState(() => ({
    slid: () => {
      setPreview((last) => ({ ...last, leaving: null }));
    },
    pop: (key: number) => {
      setPreview((last) => {
        if (last.opening?.key !== key) return last;
        const frames = framesIn(box.current as HTMLElement, thumbnail.current as HTMLElement);
        return { ...last, opening: { key, phase: 'popping', frames } };
      });
    },
  }));
  // Stryker disable next-line UpdateOperator
  const nextKey = () => ++keys.current;
  const open = (pops: boolean) => {
    const key = nextKey();
    setPreview((last) => ({
      ...last,
      opening: { key, phase: pops ? 'pressing' : 'fading' },
      reactions: null,
    }));
    if (pops)
      setTimeout(() => {
        pop(key);
      }, motionTiming().milliseconds('duration-press-in'));
  };
  return {
    box,
    thumbnail,
    frame: frameOf(preview.played),
    leaving:
      preview.leaving === null
        ? null
        : { key: String(preview.leaving), frame: frameOf(preview.leaving) },
    opening: preview.opening,
    reactions: preview.reactions,
    play: (effect: Effect, plays: boolean) => {
      const players: Record<Effect, () => void> = {
        opening: () => {
          open(plays);
        },
        yearChange: () => {
          setPreview(({ played }) => ({
            played: played + 1,
            leaving: plays ? played : null,
            opening: null,
            reactions: null,
          }));
        },
        reactions: () => {
          const key = nextKey();
          setPreview((last) => ({ ...last, opening: null, reactions: { key, plays } }));
        },
      };
      players[effect]();
    },
    slid,
  };
}
