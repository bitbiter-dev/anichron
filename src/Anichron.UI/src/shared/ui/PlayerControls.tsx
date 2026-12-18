import { ChevronRight, Layers, type LucideIcon, Pause, Play, Volume2, VolumeX } from 'lucide-react';
import { AnimatePresence, m } from 'motion/react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { focusOnMount } from '../focus';
import { roundButton } from './CloseButton';
import type { LiveState } from '../playback';
import { LivePhotoIcon } from './LivePhotoIcon';
import { motionTiming } from './motion-timing';
import { playerSlotButton } from './ReturnButton';
import { focusVariant, pressVariant, tv } from './tv';

interface LiveButtonProps {
  shown: boolean;
  live: LiveState;
  play: () => void;
}

const badgeButton = tv({
  base: 'group pointer-events-auto flex h-11 press items-center outline-none',
  variants: pressVariant,
});

const badgeFace = tv({
  base: 'relative flex items-center gap-1 rounded-full py-0.5 pr-2 pl-1.5 text-small font-semibold player-glass',
  variants: focusVariant,
});

export function LiveButton({ shown, live, play }: LiveButtonProps) {
  const { t } = useTranslation();
  if (!shown) return null;
  return (
    <Button
      aria-label={t('story.playLivePhoto')}
      onPress={play}
      data-live={live}
      className={(state) => badgeButton(state)}
    >
      {(state) => (
        <span className={badgeFace(state)}>
          <span
            aria-hidden
            className="pointer-events-none absolute -inset-px hidden live-ring rounded-full group-data-[live=loading]:block"
          />
          <LivePhotoIcon className="size-4 group-data-[live=playing]:animate-live-blink motion-reduce:group-data-[live=playing]:opacity-50" />
          {t('story.live')}
        </span>
      )}
    </Button>
  );
}

export interface BurstBadgeProps {
  count: number;
  open: () => void;
}

export function BurstBadge({ count, open }: BurstBadgeProps) {
  const { t } = useTranslation();
  if (!count) return null;
  return (
    <Button
      aria-label={t('story.openBurst', { count })}
      onPress={open}
      className={(state) => badgeButton(state)}
    >
      {(state) => (
        <span className={badgeFace(state)}>
          <Layers aria-hidden className="size-4" />
          {t('story.burstPill', { count })}
          <ChevronRight aria-hidden className="-mr-0.5 size-4" />
        </span>
      )}
    </Button>
  );
}

const playerActionStyles = tv({
  base: 'flex min-h-11 press items-center gap-2 rounded-full px-4 font-semibold',
  variants: { ...focusVariant, ...pressVariant },
});

interface PlayerActionProps {
  icon: LucideIcon;
  label: string;
  onPress: () => void;
}

export function PlayerAction({ icon: Icon, label, onPress }: PlayerActionProps) {
  return (
    <Button onPress={onPress} className={(state) => playerActionStyles(state)}>
      <Icon aria-hidden className="size-6" />
      {label}
    </Button>
  );
}

const pauseIcons = { 'viewer.play': Play, 'viewer.pause': Pause };

interface PauseButtonProps {
  label: keyof typeof pauseIcons;
  toggle: () => void;
  focusOnOpen?: boolean;
}

export function PauseButton({ label, toggle, focusOnOpen = false }: PauseButtonProps) {
  const { t } = useTranslation();
  const Icon = pauseIcons[label];
  return (
    <Button
      ref={focusOnOpen ? focusOnMount : undefined}
      aria-label={t(label)}
      onPress={toggle}
      className={(state) => roundButton(state)}
    >
      <Icon aria-hidden className="size-6" />
    </Button>
  );
}

const soundIcons = { 'story.soundOn': VolumeX, 'story.soundOff': Volume2 };

interface SoundProps {
  shown: boolean;
  label: keyof typeof soundIcons;
  toggle: () => void;
}

const soundButton = tv({
  extend: playerSlotButton,
  base: 'absolute right-2 bottom-(--player-pill-bottom)',
});

const soundSwap = { opacity: 0, scale: 0.8 };

export function Sound({ shown, label, toggle }: SoundProps) {
  const { t } = useTranslation();
  const Icon = soundIcons[label];
  if (!shown) return null;
  return (
    <Button aria-label={t(label)} onPress={toggle} className={(state) => soundButton(state)}>
      <AnimatePresence initial={false}>
        <m.span
          key={label}
          initial={soundSwap}
          animate={{ opacity: 1, scale: 1 }}
          exit={soundSwap}
          transition={{ duration: motionTiming().seconds('duration-fast') }}
          className="absolute inset-0 flex items-center justify-center"
        >
          <Icon aria-hidden className="size-6" />
        </m.span>
      </AnimatePresence>
    </Button>
  );
}
