import { useState } from 'react';

export function useAsked(act: (ids: readonly string[]) => Promise<void>) {
  const [asked, setAsked] = useState<readonly string[] | null>(null);
  return {
    asked: asked?.length ?? 0,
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
