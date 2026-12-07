import { useMatches } from '@tanstack/react-router';
import { useBackReplaced } from '../shared/top-bar';

export function useScreen() {
  return useMatches({
    select: (matches) => matches.map((match) => match.staticData.screen).at(-1),
  });
}

export function useReturnTo() {
  const parent = useScreen()?.parent;
  return useBackReplaced() ? undefined : parent;
}
