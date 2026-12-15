import { useRouter } from '@tanstack/react-router';
import { yearChangePushes } from '../../shared/animations';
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
  return {
    isSelected: user.storyYearChangeEnabled,
    isDisabled: reducesMotion(),
    onChange: (enabled: boolean) => {
      play(yearChangePushes(enabled));
      void settings.choose('storyYearChangeEnabled', enabled, 'settings.animations.notSaved');
    },
    replay: () => {
      play(yearChangePushes(user.storyYearChangeEnabled));
    },
  };
}
