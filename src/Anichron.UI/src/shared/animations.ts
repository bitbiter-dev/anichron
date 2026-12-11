import type { User } from '../api/session';
import { reducesMotion } from './reduced-motion';

export function animationsOf(user: User) {
  const moves = !reducesMotion();
  return { yearChange: moves && user.storyYearTransitionEnabled };
}
