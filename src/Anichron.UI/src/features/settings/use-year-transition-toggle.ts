import { useRouter } from '@tanstack/react-router';
import { useSignedInUser } from '../../shared/use-user';

export function useYearTransitionToggle() {
  const { settings } = useRouter().options.context;
  return {
    isSelected: useSignedInUser().storyYearTransitionEnabled,
    onChange: (enabled: boolean) => {
      settings.choose('storyYearTransitionEnabled', enabled, 'settings.yearTransitionNotSaved');
    },
  };
}
