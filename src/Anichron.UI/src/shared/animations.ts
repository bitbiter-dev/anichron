import type { User } from '../api/session';
import { reducesMotion } from './reduced-motion';

export function yearChangePushes(enabled: boolean) {
  return !reducesMotion() && enabled;
}

export function animationsOf(user: User) {
  return { yearChange: yearChangePushes(user.storyYearChangeEnabled) };
}
