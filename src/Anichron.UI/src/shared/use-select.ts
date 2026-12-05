import { useState } from 'react';
import {
  allOf,
  holdsAll,
  kept,
  noSelection,
  painted,
  ranged,
  type Selection,
  toggled,
} from './selection';

interface Painting {
  selection: Selection;
  select: boolean;
}

interface SelectState {
  selecting: boolean;
  stored: Selection;
}

export function useSelect(ids: readonly string[]) {
  const [{ selecting, stored }, setState] = useState<SelectState>(() => ({
    selecting: false,
    stored: noSelection(),
  }));
  const selection = kept(stored, ids);
  const store = (next: Selection) => {
    setState((state) => ({ ...state, stored: next }));
  };

  return {
    selecting,
    count: selection.ids.size,
    holdsAll: holdsAll(selection, ids),
    selected: [...selection.ids],
    isSelected: (index: number) => selection.ids.has(ids[index] as string),
    start: () => {
      setState((state) => ({ ...state, selecting: true }));
    },
    cancel: () => {
      setState({ selecting: false, stored: noSelection() });
    },
    toggle: (index: number, range: boolean) => {
      store(range ? ranged(selection, ids, index) : toggled(selection, ids, index));
    },
    selectAll: (all: readonly string[] = ids) => {
      setState((state) => (state.selecting ? { ...state, stored: allOf(all) } : state));
    },
    clear: () => {
      store(noSelection());
    },
    begin: (index: number): Painting => ({
      selection,
      select: !selection.ids.has(ids[index] as string),
    }),
    hold: (index: number): Painting => {
      const held = toggled(noSelection(), ids, index);
      setState({ selecting: true, stored: held });
      return { selection: held, select: true };
    },
    paint: (
      { selection: from, select }: Painting,
      all: readonly string[],
      start: number,
      end: number,
    ) => {
      store(painted(from, all, start, end, select));
    },
  };
}
