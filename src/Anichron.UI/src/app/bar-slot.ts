import { useMatches } from '@tanstack/react-router';
import { useReturnTo } from './screen';

export type BarSlot = { kind: 'return'; parent: string } | { kind: 'account' } | undefined;

export function useBarSlot(): BarSlot {
  const parent = useReturnTo();
  const declared = useMatches({
    select: (matches) => matches.map((match) => match.staticData.slot).at(-1),
  });
  if (parent !== undefined) return { kind: 'return', parent };
  return declared && { kind: declared };
}
