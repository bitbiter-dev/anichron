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

const heart =
  'M2 9.5a5.5 5.5 0 0 1 9.591-3.676.56.56 0 0 0 .818 0A5.49 5.49 0 0 1 22 9.5c0 2.29-1.5 4-3 5.5l-5.492 5.313a2 2 0 0 1-3 .019L5 15c-1.5-1.5-3-3.2-3-5.5';

function HeartShade() {
  const shade = useId();
  return (
    <g className="reaction-shade">
      <defs>
        <radialGradient id={shade} cx="35%" cy="30%" r="80%">
          <stop offset="0" />
          <stop offset="0.5" />
          <stop offset="1" />
        </radialGradient>
      </defs>
      <path d={heart} fill={`url(#${shade})`} />
      <ellipse
        cx="7.2"
        cy="8.4"
        rx="2"
        ry="1.1"
        transform="rotate(-40 7.2 8.4)"
        fill="white"
        stroke="none"
        opacity="0.3"
      />
    </g>
  );
}

const shades = { starred: null, liked: <HeartShade /> };

export function ReactionIcon({ reaction, ref }: ReactionIconProps) {
  const Icon = icons[reaction];
  return (
    <span ref={ref} className="relative flex">
      <Icon
        aria-hidden
        className={`size-6 fill-transparent reaction-lift reaction-icon group-data-selected:fill-current ${colours[reaction]}`}
      >
        {shades[reaction]}
      </Icon>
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
          data-selected={sample.shown[reaction]}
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
