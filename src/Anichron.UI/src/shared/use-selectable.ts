import type { HTMLAttributes } from 'react';
import { mergeProps } from 'react-aria/mergeProps';
import { useLongPress } from 'react-aria/useLongPress';
import { usePress } from 'react-aria/usePress';
import type { Selecting } from './use-selecting';

export interface SelectableOptions {
  label: HTMLAttributes<HTMLElement>;
  paintsWithMouse: boolean;
}

export function useSelectable(
  selecting: Selecting,
  index: number,
  id: string,
  { label, paintsWithMouse }: SelectableOptions,
): HTMLAttributes<HTMLElement> {
  const { select, drag } = selecting;
  const { pressProps } = usePress({
    onPressStart: drag.pressStart,
    onPress: ({ shiftKey }) => {
      selecting.press(index, shiftKey);
    },
  });
  const { longPressProps } = useLongPress({
    isDisabled: select.selecting,
    onLongPress: () => {
      drag.hold(index);
    },
  });
  const mode = select.selecting
    ? {
        role: 'checkbox',
        'aria-checked': select.isSelected(index),
        'data-selecting': true,
        onPointerDown: drag.press(index, paintsWithMouse),
        ...label,
      }
    : { role: 'button' };
  return mergeProps(pressProps, longPressProps, mode, {
    tabIndex: 0,
    'data-index': index,
    'data-id': id,
    onKeyDown: selecting.selectAll.key,
  });
}
