import { type HistoryState, redirect } from '@tanstack/react-router';
import type { selectionSearch } from '../shared/selection-entry';
import type { Back } from './back';

interface Entering {
  cause: 'preload' | 'enter' | 'stay';
  context: { back: Back };
  location: { state: HistoryState };
  search: ReturnType<typeof selectionSearch>;
}

export function enterUnselected({ cause, context, location, search }: Entering) {
  if (cause !== 'enter' || !search.selecting) return undefined;
  if (location.state.overScreen) return context.back.leave();
  throw redirect({ search: {} });
}

interface Move {
  fromLocation?: { pathname: string; search: object };
  toLocation: { pathname: string; search: object };
}

export function turnsSelection({ fromLocation, toLocation }: Move) {
  return (
    fromLocation?.pathname === toLocation.pathname &&
    'selecting' in fromLocation.search !== 'selecting' in toLocation.search
  );
}
