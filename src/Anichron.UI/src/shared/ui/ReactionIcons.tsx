import { EyeOff, Heart, Star } from 'lucide-react';
import { type Ref, useId } from 'react';
import { Button, ToggleButton } from 'react-aria-components';
import { type Reaction, useReactionSample } from '../reactions';
import { focusVariant, pressVariant, tv } from './tv';

const icons = { starred: Star, liked: Heart };

const reactionStyles = tv({
  slots: {
    mark: 'relative flex',
    icon: 'size-6 fill-transparent reaction-lift reaction-icon',
  },
  variants: {
    reaction: { starred: {}, liked: {} },
    isSelected: { true: { mark: 'reaction-on', icon: 'fill-current' } },
  },
  compoundVariants: [
    { reaction: 'starred', isSelected: true, class: { icon: 'text-player-star' } },
    { reaction: 'liked', isSelected: true, class: { icon: 'text-player-like' } },
  ],
});

interface ReactionIconProps {
  reaction: Reaction;
  isSelected: boolean;
  ref: Ref<HTMLSpanElement>;
}

const heart =
  'M2 9.5a5.5 5.5 0 0 1 9.591-3.676.56.56 0 0 0 .818 0A5.49 5.49 0 0 1 22 9.5c0 2.29-1.5 4-3 5.5l-5.492 5.313a2 2 0 0 1-3 .019L5 15c-1.5-1.5-3-3.2-3-5.5';

const star =
  'M11.525 2.295a.53.53 0 0 1 .95 0l2.31 4.679a2.12 2.12 0 0 0 1.595 1.16l5.166.756a.53.53 0 0 1 .294.904l-3.736 3.638a2.12 2.12 0 0 0-.611 1.878l.882 5.14a.53.53 0 0 1-.771.56l-4.618-2.428a2.12 2.12 0 0 0-1.973 0L6.396 21.01a.53.53 0 0 1-.77-.56l.881-5.139a2.12 2.12 0 0 0-.611-1.879L2.16 9.795a.53.53 0 0 1 .294-.906l5.165-.755a2.12 2.12 0 0 0 1.597-1.16z';

interface ShadeProps {
  path: string;
  shine: { cx: number; cy: number; turn: number };
  glints?: boolean;
}

function Glint({ path }: { path: string }) {
  const clip = useId();
  return (
    <>
      <clipPath id={clip}>
        <path d={path} />
      </clipPath>
      <g clipPath={`url(#${clip})`} stroke="none">
        <polygon className="reaction-glint" points="-2,0 3,0 -3,24 -8,24" />
      </g>
    </>
  );
}

function Shade({ path, shine, glints = false }: ShadeProps) {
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
      <path d={path} fill={`url(#${shade})`} />
      <ellipse
        cx={shine.cx}
        cy={shine.cy}
        rx="2"
        ry="1.1"
        transform={`rotate(${String(shine.turn)} ${String(shine.cx)} ${String(shine.cy)})`}
        stroke="none"
        opacity="0.3"
      />
      {glints && <Glint path={path} />}
    </g>
  );
}

const shades = {
  starred: <Shade path={star} shine={{ cx: 10.6, cy: 8.6, turn: -30 }} glints />,
  liked: <Shade path={heart} shine={{ cx: 7.2, cy: 8.4, turn: -40 }} />,
};

export function ReactionIcon({ reaction, isSelected, ref }: ReactionIconProps) {
  const Icon = icons[reaction];
  const styles = reactionStyles({ reaction, isSelected });
  return (
    <span ref={ref} className={styles.mark()}>
      <Icon aria-hidden className={styles.icon()}>
        {shades[reaction]}
      </Icon>
    </span>
  );
}

export function HideIcon({ ref }: { ref: Ref<HTMLSpanElement> }) {
  return (
    <span ref={ref} className="relative flex">
      <EyeOff aria-hidden className="size-6" />
    </span>
  );
}

const actionStyles = tv({
  base: 'flex size-(--player-action) press items-center justify-center rounded-full',
  variants: { ...focusVariant, ...pressVariant },
});

interface ReactionToggleProps {
  reaction: Reaction;
  label: string;
  isSelected: boolean;
  onChange: (isSelected: boolean) => void;
  reacts: boolean;
  attach: Ref<HTMLSpanElement>;
}

export function ReactionToggle({ reaction, label, reacts, attach, ...props }: ReactionToggleProps) {
  return (
    <ToggleButton
      {...props}
      aria-label={label}
      data-reacts={reacts || undefined}
      className={(state) => actionStyles(state)}
    >
      {({ isSelected }) => (
        <ReactionIcon reaction={reaction} isSelected={isSelected} ref={attach} />
      )}
    </ToggleButton>
  );
}

interface HideButtonProps {
  label: string;
  onPress: () => void;
  attach: Ref<HTMLSpanElement>;
}

export function HideButton({ label, onPress, attach }: HideButtonProps) {
  return (
    <Button aria-label={label} onPress={onPress} className={(state) => actionStyles(state)}>
      <HideIcon ref={attach} />
    </Button>
  );
}

const sampleButton = 'flex size-11 items-center justify-center';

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
          data-reacts={plays || undefined}
          className={sampleButton}
        >
          <ReactionIcon
            reaction={reaction}
            isSelected={sample.shown[reaction] === true}
            ref={sample.attachIcon[reaction]}
          />
        </span>
      ))}
      <span className={sampleButton}>
        <HideIcon ref={attachEye} />
      </span>
    </span>
  );
}
