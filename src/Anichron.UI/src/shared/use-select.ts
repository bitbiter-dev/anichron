import type { ParseKeys } from 'i18next';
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
import { useReset } from './use-reset';
import { type BackTo, useSelectionEntry } from './use-selection-entry';

interface Painting {
  selection: Selection;
  select: boolean;
}

interface Turn {
  label: ParseKeys;
  press: () => void;
}

export function useSelect(ids: readonly string[], backTo: BackTo) {
  const { selecting, underway, holds, start, ...entry } = useSelectionEntry();
  const end = () => {
    entry.end(backTo);
  };
  const [stored, setStored] = useState(noSelection);
  useReset(selecting, () => {
    if (!selecting) setStored(noSelection());
  });
  const selection = kept(stored, ids);
  const turn: Turn = selecting
    ? { label: 'cancel', press: end }
    : { label: 'select.select', press: start };

  return {
    selecting,
    count: selection.ids.size,
    holdsAll: holdsAll(selection, ids),
    selected: [...selection.ids],
    isSelected: (index: number) => selection.ids.has(ids[index] as string),
    turn,
    end,
    toggle: (index: number, range: boolean) => {
      setStored(range ? ranged(selection, ids, index) : toggled(selection, ids, index));
    },
    selectAll: (all: readonly string[] = ids) => {
      if (holds()) setStored(allOf(all));
    },
    clear: () => {
      setStored(noSelection());
    },
    begin: (index: number): Painting => ({
      selection,
      select: !selection.ids.has(ids[index] as string),
    }),
    hold: (index: number): Painting => {
      const held = toggled(noSelection(), ids, index);
      start();
      setStored(held);
      return { selection: held, select: true };
    },
    paint: (
      { selection: from, select }: Painting,
      all: readonly string[],
      first: number,
      last: number,
    ) => {
      if (underway()) setStored(painted(from, all, first, last, select));
    },
  };
}
