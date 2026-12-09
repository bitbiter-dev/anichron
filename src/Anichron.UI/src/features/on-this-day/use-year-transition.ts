import { useSignedInUser } from '../../shared/use-user';

export function useYearTransition(year: number | null) {
  return useSignedInUser().storyYearTransitionEnabled ? year : null;
}
