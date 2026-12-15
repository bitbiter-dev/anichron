import { useSignedInUser } from '../../shared/use-user';

export type DayPart = 'morning' | 'afternoon' | 'evening';

export function greetingOf(hour: number): DayPart {
  if (hour < 5 || hour >= 18) return 'evening';
  return hour < 12 ? 'morning' : 'afternoon';
}

export function useGreeting() {
  const { username } = useSignedInUser();
  return { key: `settings.greeting.${greetingOf(new Date().getHours())}`, name: username } as const;
}
