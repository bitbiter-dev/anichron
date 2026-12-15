import { useState } from 'react';

interface Preview {
  played: number;
  leaving: number | null;
}

export function frameOf(played: number) {
  return played % 2;
}

export function useAnimationPreview() {
  const [preview, setPreview] = useState<Preview>({ played: 0, leaving: null });
  const [slid] = useState(() => () => {
    setPreview(({ played }) => ({ played, leaving: null }));
  });
  return {
    frame: frameOf(preview.played),
    leaving:
      preview.leaving === null
        ? null
        : { key: String(preview.leaving), frame: frameOf(preview.leaving) },
    play: (pushes: boolean) => {
      setPreview(({ played }) => ({ played: played + 1, leaving: pushes ? played : null }));
    },
    slid,
  };
}
