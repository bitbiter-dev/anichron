import { openingTiming, usePop } from '../../shared/pop';
import { PopFrame } from '../../shared/ui/PopFrame';
import { Push } from '../../shared/ui/Push';
import sample from '../../shared/ui/glass-sample.webp';
import type { useAnimationPreview } from './use-animation-preview';

type Preview = ReturnType<typeof useAnimationPreview>;
type Opening = NonNullable<Preview['opening']>;

interface AnimationPreviewProps {
  preview: Preview;
}

export function AnimationPreview({ preview }: AnimationPreviewProps) {
  const { box, thumbnail, leaving, opening, frame, slid } = preview;
  return (
    <div
      ref={box}
      aria-hidden
      data-testid="animation-preview"
      className="relative h-48 overflow-hidden rounded-field bg-player"
    >
      <Push
        leaving={
          leaving && {
            key: leaving.key,
            direction: 'forward',
            frame: <Frame frame={leaving.frame} />,
            bar: null,
          }
        }
        done={slid}
      >
        <Frame frame={frame} />
      </Push>
      {opening && <OpeningPreview key={opening.key} opening={opening} thumbnail={thumbnail} />}
    </div>
  );
}

interface OpeningPreviewProps {
  opening: Opening;
  thumbnail: Preview['thumbnail'];
}

function OpeningPreview({ opening, thumbnail }: OpeningPreviewProps) {
  if (opening.phase === 'popping') return <Popping frames={opening.frames} />;
  if (opening.phase === 'fading')
    return (
      <div
        data-opening="fade"
        className="absolute inset-0 bg-player transition-opacity duration-(--duration-story-fade) starting:opacity-0"
      >
        <img src={sample} alt="" className="size-full object-contain" />
      </div>
    );
  return (
    <div data-pressed className="absolute inset-0 flex items-center justify-center bg-player">
      <span
        ref={thumbnail}
        data-opening="press"
        className="relative size-16 press-inner overflow-hidden rounded-full"
      >
        <img src={sample} alt="" className="size-full thumbnail-crop object-cover" />
      </span>
    </div>
  );
}

function stays() {
  return undefined;
}

function Popping({ frames }: { frames: Extract<Opening, { phase: 'popping' }>['frames'] }) {
  const play = usePop(frames, openingTiming, stays);
  return <PopFrame play={play} src={sample} />;
}

function Frame({ frame }: { frame: number }) {
  return (
    <img
      src={sample}
      alt=""
      data-frame={frame}
      className="absolute inset-0 size-full object-cover data-[frame=1]:-scale-x-100"
    />
  );
}
