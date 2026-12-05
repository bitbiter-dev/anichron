export function focusOnMount(element: HTMLElement | null) {
  setTimeout(() => {
    (element as HTMLElement).focus({ preventScroll: true });
  }, 0);
  return () => undefined;
}
