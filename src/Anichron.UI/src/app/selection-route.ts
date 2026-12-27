import { type HistoryState, type ParsedLocation, redirect } from '@tanstack/react-router';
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

interface Place {
  pathname: string;
  search: object;
  state: ParsedLocation['state'];
}

interface Move {
  fromLocation?: Place;
  toLocation: Place;
}

export function staysPut({ fromLocation, toLocation }: Move) {
  if (fromLocation?.pathname !== toLocation.pathname) return false;
  return (
    fromLocation.state.__TSR_key === toLocation.state.__TSR_key ||
    'selecting' in fromLocation.search !== 'selecting' in toLocation.search
  );
}
