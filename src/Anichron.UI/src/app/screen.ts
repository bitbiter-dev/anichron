import { useLocation, useMatches } from '@tanstack/react-router';
import { useSelectionEntry } from '../shared/use-selection-entry';

export function useScreen() {
  return useMatches({
    select: (matches) => matches.map((match) => match.staticData.screen).at(-1),
  });
}

export function useReturnTo() {
  const screen = useScreen();
  const own = useLocation({ select: ({ pathname }) => pathname });
  const { selecting } = useSelectionEntry();
  return selecting && screen?.selects ? own : screen?.parent;
}
