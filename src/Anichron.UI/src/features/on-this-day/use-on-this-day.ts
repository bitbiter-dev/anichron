import { useSignedInUser } from '../../shared/use-user';
import { hasPhotos } from './day';
import { useToday } from './use-today';

export function useOnThisDay() {
  const user = useSignedInUser();
  const today = useToday();
  return hasPhotos(user)
    ? ({ shows: 'day', today } as const)
    : ({ shows: 'noPhotos', hint: !user.isAdmin } as const);
}
