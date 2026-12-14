import type { SliderState } from 'react-aria-components';

export function filled(fraction: number) {
  return { width: `${String(fraction * 100)}%` };
}

export function shownValue(state: SliderState, valueLabel?: (value: number) => string) {
  return valueLabel ? valueLabel(state.getThumbValue(0)) : state.getThumbValueLabel(0);
}
