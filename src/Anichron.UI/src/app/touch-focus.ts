import { setInteractionModality } from 'react-aria/useFocusVisible';
import { listen } from '../shared/listen';

export function countStandInClicksAsTouch() {
  let pointerLast = false;
  const capturing = { capture: true };
  const stops = [
    listen(document, 'pointerdown', () => (pointerLast = true), capturing),
    listen(document, 'keydown', () => (pointerLast = false), capturing),
    listen(
      document.documentElement,
      'click',
      ({ isTrusted }) => {
        if (pointerLast && !isTrusted) setInteractionModality('pointer');
      },
      capturing,
    ),
  ];
  return () => {
    for (const stop of stops) stop();
  };
}
