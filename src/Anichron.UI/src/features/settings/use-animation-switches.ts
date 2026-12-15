import { useRouter } from '@tanstack/react-router';
import { plays } from '../../shared/animations';
import { reducesMotion } from '../../shared/reduced-motion';
import { useSignedInUser } from '../../shared/use-user';

export type Effect = 'opening' | 'yearChange';

function switchOf(effect: Effect) {
  return effect === 'opening'
    ? ({ setting: 'storyOpeningEnabled', notSaved: 'settings.animations.openingNotSaved' } as const)
    : ({
        setting: 'storyYearChangeEnabled',
        notSaved: 'settings.animations.yearChangeNotSaved',
      } as const);
}

export function useAnimationsSummary() {
  const user = useSignedInUser();
  const chosen = [user.storyOpeningEnabled, user.storyYearChangeEnabled];
  if (chosen.every(Boolean)) return 'settings.animations.on';
  return chosen.some(Boolean) ? 'settings.animations.some' : 'settings.animations.off';
}

export function useAnimationSwitch(effect: Effect, play: (effect: Effect, plays: boolean) => void) {
  const { settings } = useRouter().options.context;
  const { setting, notSaved } = switchOf(effect);
  const enabled = useSignedInUser()[setting];
  return {
    isSelected: enabled,
    isDisabled: reducesMotion(),
    onChange: (chosen: boolean) => {
      play(effect, plays(chosen));
      void settings.choose(setting, chosen, notSaved);
    },
    replay: () => {
      play(effect, plays(enabled));
    },
  };
}
