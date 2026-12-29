export function ringsIn(element: ParentNode) {
  return document.documentElement.hasAttribute('data-rings-hidden')
    ? []
    : [...element.querySelectorAll('[class*="focus-ring"]')];
}
