import { useTranslation } from 'react-i18next';
import { ReactionSample } from '../../shared/ui/ReactionIcons';
import { Push } from '../../shared/ui/Push';
import sample from '../../shared/ui/glass-sample.webp';
import { type useAnimationPreview, yearLabelOf } from './use-animation-preview';

interface AnimationPreviewProps {
  preview: ReturnType<typeof useAnimationPreview>;
}

export function AnimationPreview({ preview }: AnimationPreviewProps) {
  const { leaving, reactions, frame, slid } = preview;
  return (
    <div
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
      {reactions && (
        <div className="absolute inset-x-0 bottom-3 flex justify-center">
          <ReactionSample key={reactions.key} plays={reactions.plays} />
        </div>
      )}
    </div>
  );
}

function Frame({ frame }: { frame: number }) {
  const { t } = useTranslation();
  return (
    <div data-frame={frame} className="group absolute inset-0">
      <img
        src={sample}
        alt=""
        className="size-full object-cover group-data-[frame=1]:-scale-x-100"
      />
      <span className="absolute inset-0 flex items-center justify-center bg-player/30 text-headline text-on-player">
        {t(yearLabelOf(frame))}
      </span>
    </div>
  );
}
