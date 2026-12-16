import { EyeOff, Heart, Star } from 'lucide-react';
import { type Ref, useId } from 'react';
import { type Reaction, useReactionSample } from '../reactions';

const icons = { starred: Star, liked: Heart };

const colours = {
  starred: 'group-data-selected:text-player-star',
  liked: 'group-data-selected:text-player-like',
};

interface ReactionIconProps {
  reaction: Reaction;
  ref: Ref<HTMLSpanElement>;
}

export function ReactionIcon({ reaction, ref }: ReactionIconProps) {
  const Icon = icons[reaction];
  return (
    <span ref={ref} className="relative flex">
      <Icon
        aria-hidden
        className={`size-6 fill-transparent reaction-icon group-data-selected:fill-current ${colours[reaction]}`}
      />
    </span>
  );
}

const strokes = {
  fill: 'none',
  stroke: 'currentColor',
  strokeWidth: 2,
  strokeLinecap: 'round',
  strokeLinejoin: 'round',
} as const;

export function HideIcon({ ref }: { ref: Ref<HTMLSpanElement> }) {
  const gap = useId();
  return (
    <span ref={ref} className="relative flex">
      <EyeOff aria-hidden data-rest className="size-6" />
      <svg
        aria-hidden
        data-drawn
        viewBox="0 0 24 24"
        className="absolute inset-0 size-6 opacity-0"
        {...strokes}
      >
        <mask id={gap} maskUnits="userSpaceOnUse" x="0" y="0" width="24" height="24">
          <rect width="24" height="24" fill="white" stroke="none" />
          <path
            data-strike
            d="m2 2 20 20"
            stroke="black"
            strokeWidth={5}
            pathLength={1}
            strokeDasharray={1}
          />
        </mask>
        <g mask={`url(#${gap})`}>
          <g data-eye className="origin-center [transform-box:fill-box]">
            <path d="M2.062 12.348a1 1 0 0 1 0-.696 10.75 10.75 0 0 1 19.876 0 1 1 0 0 1 0 .696 10.75 10.75 0 0 1-19.876 0" />
            <circle cx="12" cy="12" r="3" />
          </g>
        </g>
        <path data-strike d="m2 2 20 20" pathLength={1} strokeDasharray={1} />
      </svg>
    </span>
  );
}

export const reactionButtonStyles = 'group flex size-11 items-center justify-center';

export function ReactionSample({ plays }: { plays: boolean }) {
  const sample = useReactionSample(plays);
  const { attachEye } = sample;
  return (
    <span
      data-testid="reaction-sample"
      className="flex gap-2 rounded-full p-1 text-on-player player-glass"
    >
      {(['starred', 'liked'] as const).map((reaction) => (
        <span
          key={reaction}
          data-reaction={reaction}
          data-selected={sample.shown[reaction] || undefined}
          data-reacts={plays || undefined}
          className={reactionButtonStyles}
        >
          <ReactionIcon reaction={reaction} ref={sample.attachIcon[reaction]} />
        </span>
      ))}
      <span className={reactionButtonStyles}>
        <HideIcon ref={attachEye} />
      </span>
    </span>
  );
}
