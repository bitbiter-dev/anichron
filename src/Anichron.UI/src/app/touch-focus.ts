import { setInteractionModality } from 'react-aria/useFocusVisible';
import { listen } from '../shared/listen';

export function keepTouchFocusHidden() {
  let pressed = false;
  const stops = [
    listen(
      document,
      'pointerdown',
      () => {
        pressed = true;
      },
      true,
    ),
    listen(
      document,
      'keydown',
      () => {
        pressed = false;
      },
      true,
    ),
    listen(
      document,
      'click',
      (event) => {
        if (pressed && !event.isTrusted) setInteractionModality('pointer');
      },
      true,
    ),
  ];
  return () => {
    for (const stop of stops) stop();
  };
}
