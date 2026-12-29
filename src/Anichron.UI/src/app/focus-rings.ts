import { listen } from '../shared/listen';

export function showRingsAfterKeys() {
  const capturing = { capture: true };
  let keyActs: boolean | undefined;
  const hide = (hidden: boolean) => {
    document.documentElement.toggleAttribute('data-rings-hidden', hidden);
  };
  const letKeyAct = () => {
    keyActs = true;
    setTimeout(() => {
      keyActs = false;
    }, 0);
  };
  const stops = [
    listen(
      document,
      'keydown',
      () => {
        hide(false);
        letKeyAct();
      },
      capturing,
    ),
    ...['keypress', 'keyup'].map((type) => listen(document, type, letKeyAct, capturing)),
    listen(
      document,
      'pointerdown',
      () => {
        hide(true);
      },
      capturing,
    ),
    listen(
      document,
      'click',
      () => {
        if (!keyActs) hide(true);
      },
      capturing,
    ),
  ];
  hide(true);
  return () => {
    for (const stop of stops) stop();
    hide(false);
  };
}
