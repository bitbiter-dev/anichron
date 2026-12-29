export function ringsIn(element: ParentNode) {
  const hidden = document.documentElement.hasAttribute('data-rings-hidden');
  return [...element.querySelectorAll('[class*="focus-ring"]')].filter(
    (ringed) => !hidden || ringed instanceof HTMLInputElement,
  );
}
