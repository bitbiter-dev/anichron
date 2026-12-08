import type { User } from '../../api/session';
import { useUser } from '../../shared/use-user';

export function useYearTransition(year: number | null) {
  return (useUser() as User).storyYearTransitionEnabled ? year : null;
}
