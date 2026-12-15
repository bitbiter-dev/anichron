import type { User } from '../api/session';
import { reducesMotion } from './reduced-motion';

export function plays(enabled: boolean) {
  return !reducesMotion() && enabled;
}

export function animationsOf(user: User) {
  return {
    opening: plays(user.storyOpeningEnabled),
    yearChange: plays(user.storyYearChangeEnabled),
  };
}
