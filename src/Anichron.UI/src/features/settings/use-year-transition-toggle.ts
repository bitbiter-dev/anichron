import { useRouter } from '@tanstack/react-router';
import type { User } from '../../api/session';
import { actionFailure } from '../../shared/messages';
import { useUser } from '../../shared/use-user';

export function useYearTransitionToggle() {
  const { settings, toasts } = useRouter().options.context;
  return {
    isSelected: (useUser() as User).storyYearTransitionEnabled,
    onChange: (enabled: boolean) => {
      settings.choose('storyYearTransitionEnabled', enabled).catch((error: unknown) => {
        toasts.show({
          message: actionFailure(error, new Map(), 'settings.yearTransitionNotSaved'),
        });
      });
    },
  };
}
