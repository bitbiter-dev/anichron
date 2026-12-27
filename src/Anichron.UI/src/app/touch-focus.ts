import { setInteractionModality } from 'react-aria/useFocusVisible';
import { listen } from '../shared/listen';

export function keepTouchFocusHidden() {
  let pointerLast = false;
  const first = { capture: true };
  const stops = [
    listen(document, 'pointerdown', () => (pointerLast = true), first),
    listen(document, 'keydown', () => (pointerLast = false), first),
    listen(
      document,
      'click',
      ({ isTrusted }) => {
        if (pointerLast && !isTrusted) setInteractionModality('pointer');
      },
      first,
    ),
  ];
  return () => {
    for (const stop of stops) stop();
  };
}
