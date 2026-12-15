import { Push } from '../../shared/ui/Push';
import sample from '../../shared/ui/glass-sample.webp';
import { frameOf, type useAnimationPreview } from './use-animation-preview';

interface AnimationPreviewProps {
  preview: ReturnType<typeof useAnimationPreview>;
}

export function AnimationPreview({ preview }: AnimationPreviewProps) {
  const { leaving } = preview;
  return (
    <div
      aria-hidden
      data-testid="animation-preview"
      className="relative h-48 overflow-hidden rounded-field bg-player"
    >
      <Push
        leaving={
          leaving === null
            ? null
            : {
                key: String(leaving),
                direction: 'forward',
                frame: <Frame frame={frameOf(leaving)} />,
                bar: null,
              }
        }
        done={preview.slid}
      >
        <Frame frame={preview.frame} />
      </Push>
    </div>
  );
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
