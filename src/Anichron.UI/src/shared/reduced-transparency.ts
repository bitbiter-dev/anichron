export function reducesTransparency() {
  return window.matchMedia('(prefers-reduced-transparency: reduce)').matches;
}
