import { listen } from '../shared/listen';

export function stopTouchMenus() {
  return listen(document, 'contextmenu', (event) => {
    const touched = event instanceof PointerEvent && event.pointerType === 'touch';
    const field =
      event.target instanceof Element && event.target.matches('input, textarea, [contenteditable]');
    if (touched && !field) event.preventDefault();
  });
}
