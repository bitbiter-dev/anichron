import { Pause, Play, Volume2, VolumeX } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { focusOnMount } from '../focus';
import { roundButton } from './CloseButton';
import type { LiveState } from '../playback';
import { LivePhotoIcon } from './LivePhotoIcon';

interface LiveButtonProps {
  shown: boolean;
  live: LiveState;
  play: () => void;
}

export function LiveButton({ shown, live, play }: LiveButtonProps) {
  const { t } = useTranslation();
  if (!shown) return null;
  return (
    <Button
      aria-label={t('story.playLivePhoto')}
      onPress={play}
      data-live={live}
      className="group pointer-events-auto flex h-11 press items-center outline-none"
    >
      <span className="relative flex items-center gap-1 rounded-full py-0.5 pr-2 pl-1.5 text-small font-semibold player-glass group-data-focus-visible:focus-ring">
        <span
          aria-hidden
          className="pointer-events-none absolute -inset-px hidden live-ring rounded-full group-data-[live=loading]:block"
        />
        <LivePhotoIcon className="size-4 group-data-[live=playing]:animate-live-blink motion-reduce:group-data-[live=playing]:opacity-50" />
        {t('story.live')}
      </span>
    </Button>
  );
}

export const pillActionStyles =
  'flex min-h-11 items-center gap-2 rounded-full px-4 font-semibold outline-none focus-visible:focus-ring press';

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
      className={roundButton}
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

export function Sound({ shown, label, toggle }: SoundProps) {
  const { t } = useTranslation();
  const Icon = soundIcons[label];
  if (!shown) return null;
  return (
    <Button
      aria-label={t(label)}
      onPress={toggle}
      className="absolute right-2 bottom-[calc(env(safe-area-inset-bottom)+1.25rem)] flex size-11 press items-center justify-center rounded-full bg-player/40 outline-none focus-visible:focus-ring"
    >
      <Icon aria-hidden className="size-1/2" />
    </Button>
  );
}
