import { tv } from './tv';

export const pillStyles = tv({
  base: 'flex h-(--pill-height) pill-width rounded-full p-1 glass-card',
});

export const tabRowStyles = 'relative flex flex-1';

export const knobStyles =
  'absolute inset-y-0 left-0 rounded-full tab-knob transition-transform duration-(--duration-base) ease-out';
