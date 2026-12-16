import { useState } from 'react';
import { useHeld } from './use-held';

export function useAsked(act: (ids: readonly string[]) => Promise<void>) {
  const [asked, setAsked] = useState<readonly string[] | null>(null);
  const held = useHeld(asked ?? undefined);
  return {
    isOpen: held.isOpen,
    asked: held.shown?.length ?? 0,
    ask: (ids: readonly string[]) => () => {
      setAsked(ids);
    },
    cancel: () => {
      setAsked(null);
    },
    confirm: () => {
      setAsked(null);
      void act(asked as readonly string[]);
    },
  };
}
