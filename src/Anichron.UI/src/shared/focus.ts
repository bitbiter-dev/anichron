export function focusOnMount(element: HTMLElement | null) {
  requestAnimationFrame(() => {
    (element as HTMLElement).focus({ preventScroll: true });
  });
  return () => undefined;
}
