import { openingTiming, usePop } from '../../shared/pop';
import { PopFrame } from '../../shared/ui/PopFrame';
import { ReactionSample } from '../../shared/ui/ReactionIcons';
import { Push } from '../../shared/ui/Push';
import { pressVariant, tv } from '../../shared/ui/tv';
import sample from '../../shared/ui/glass-sample.webp';
import type { useAnimationPreview } from './use-animation-preview';

type Preview = ReturnType<typeof useAnimationPreview>;
type Opening = NonNullable<Preview['opening']>;

interface AnimationPreviewProps {
  preview: Preview;
}

export function AnimationPreview({ preview }: AnimationPreviewProps) {
  const { box, thumbnail, leaving, opening, reactions, frame, slid } = preview;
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
      {reactions && (
        <div className="absolute inset-x-0 bottom-3 flex justify-center">
          <ReactionSample key={reactions.key} plays={reactions.plays} />
        </div>
      )}
    </div>
  );
}

interface OpeningPreviewProps {
  opening: Opening;
  thumbnail: Preview['thumbnail'];
}

const pressedThumbnail = tv({
  base: 'relative size-16 press-inner overflow-hidden rounded-full starting:scale-100',
  variants: pressVariant,
});

function OpeningPreview({ opening, thumbnail }: OpeningPreviewProps) {
  if (opening.phase === 'popping') return <Popping frames={opening.frames} />;
  if (opening.phase === 'fading')
    return (
      <div
        data-opening={opening.phase}
        className="absolute inset-0 bg-player transition-opacity duration-(--duration-story-fade) starting:opacity-0"
      >
        <img src={sample} alt="" className="size-full object-contain" />
      </div>
    );
  return (
    <div className="absolute inset-0 flex items-center justify-center bg-player">
      <span
        ref={thumbnail}
        data-opening={opening.phase}
        className={pressedThumbnail({ isPressed: true })}
      >
        <img src={sample} alt="" className="size-full thumbnail-crop object-cover" />
      </span>
    </div>
  );
}

function Popping({ frames }: { frames: Extract<Opening, { phase: 'popping' }>['frames'] }) {
  const play = usePop(frames, openingTiming);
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
