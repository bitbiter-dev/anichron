import { useRouter } from '@tanstack/react-router';
import { animationsOf } from '../../shared/animations';
import { reducesMotion } from '../../shared/reduced-motion';
import { useSignedInUser } from '../../shared/use-user';

export function useAnimationsSummary() {
  return useSignedInUser().storyYearChangeEnabled
    ? 'settings.animations.on'
    : 'settings.animations.off';
}

export function useYearChangeSwitch(play: (pushes: boolean) => void) {
  const { settings } = useRouter().options.context;
  const user = useSignedInUser();
  const pushes = (enabled: boolean) =>
    animationsOf({ ...user, storyYearChangeEnabled: enabled }).yearChange;
  return {
    isSelected: user.storyYearChangeEnabled,
    isDisabled: reducesMotion(),
    onChange: (enabled: boolean) => {
      play(pushes(enabled));
      void settings.choose('storyYearChangeEnabled', enabled, 'settings.animations.notSaved');
    },
    replay: () => {
      play(pushes(user.storyYearChangeEnabled));
    },
  };
}
