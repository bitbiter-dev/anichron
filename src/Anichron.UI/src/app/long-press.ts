import { listen } from '../shared/listen';

export function stopTouchMenus() {
  return listen(document, 'contextmenu', (event) => {
    const touched = event instanceof PointerEvent && event.pointerType === 'touch';
    const copyable =
      event.target instanceof Element &&
      event.target.closest('input, textarea, [contenteditable], pre') !== null;
    if (touched && !copyable) event.preventDefault();
  });
}
