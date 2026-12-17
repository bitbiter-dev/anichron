import type { User } from '../api/session';
import { reducesMotion } from './reduced-motion';

function settingsOfEffects() {
  return {
    opening: 'storyOpeningEnabled',
    yearChange: 'storyYearChangeEnabled',
    reactions: 'storyReactionsEnabled',
  } as const;
}

export type Effect = keyof ReturnType<typeof settingsOfEffects>;

export function effects() {
  return Object.keys(settingsOfEffects()) as Effect[];
}

export function settingOf(effect: Effect) {
  return settingsOfEffects()[effect];
}

export function plays(enabled: boolean) {
  return !reducesMotion() && enabled;
}

export function animationsOf(user: User) {
  return Object.fromEntries(
    effects().map((effect) => [effect, plays(user[settingOf(effect)])]),
  ) as Record<Effect, boolean>;
}
