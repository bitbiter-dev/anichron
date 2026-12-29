import type { Locator } from '@playwright/test';

export const brokenLabels = (screen: Locator, width: number) =>
  screen.evaluate((root, screenWidth) => {
    interface Box {
      left: number;
      right: number;
      top: number;
      bottom: number;
    }
    interface Label {
      name: string;
      icon: boolean;
      owner: Element;
      fixed: Element | null;
      box: Box;
    }

    const slack = 1;
    const shorten = ({ left, right, top, bottom }: Box): Box => {
      const leading = (bottom - top) * 0.2;
      return { left, right, top: top + leading, bottom: bottom - leading };
    };
    const ancestors = (element: Element) => {
      const found: Element[] = [];
      for (let at: Element | null = element; at; at = at.parentElement) found.push(at);
      return found;
    };
    const isForScreenReaders = (element: Element) =>
      ancestors(element).some((one) => {
        const { width: across, height: down } = one.getBoundingClientRect();
        return across <= 1 && down <= 1;
      });
    const inNeighbour = (element: Element) => element.closest('[data-neighbour]') !== null;
    const shows = (element: Element) =>
      element.checkVisibility({ opacityProperty: true, visibilityProperty: true });
    const scrolls = (overflow: string) => overflow === 'auto' || overflow === 'scroll';

    function cutBy(element: Element, box: Box) {
      let inScroller = false;
      for (const one of ancestors(element)) {
        const { overflowX, overflowY, position } = getComputedStyle(one);
        if (one === document.documentElement || one === document.body) break;
        const edge = one.getBoundingClientRect();
        if (scrolls(overflowX)) {
          if (box.right <= edge.left || box.left >= edge.right) return 'scrolled away';
          inScroller = true;
        } else if (
          overflowX !== 'visible' &&
          !inScroller &&
          (box.left < edge.left - slack || box.right > edge.right + slack)
        )
          return 'cut sideways';
        if (
          overflowY !== 'visible' &&
          !scrolls(overflowY) &&
          (box.top < edge.top - slack || box.bottom > edge.bottom + slack)
        )
          return 'cut in height';
        if (position === 'fixed') break;
      }
      if (!inScroller && (box.left < -slack || box.right > screenWidth + slack))
        return 'off the screen';
      return null;
    }

    const found: Label[] = [];
    const broken: string[] = [];
    const add = (name: string, element: Element, box: Box) => {
      const cut = cutBy(element, box);
      if (cut === 'scrolled away') return;
      if (cut) broken.push(`${name}: ${cut}`);
      found.push({
        name,
        icon: element instanceof SVGElement,
        owner: element.closest('a, button, label, [role="slider"]') ?? element,
        fixed:
          ancestors(element).find((one) =>
            ['fixed', 'sticky'].includes(getComputedStyle(one).position),
          ) ?? null,
        box,
      });
    };

    const texts = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    while (texts.nextNode()) {
      const node = texts.currentNode;
      const parent = node.parentElement;
      const name = (node.textContent ?? '').trim();
      if (
        !parent ||
        name === '' ||
        !shows(parent) ||
        isForScreenReaders(parent) ||
        inNeighbour(parent)
      )
        continue;
      const range = document.createRange();
      range.selectNodeContents(node);
      for (const line of range.getClientRects())
        if (line.width > 0) add(name, parent, shorten(line));
    }
    for (const icon of root.querySelectorAll('a svg, button svg')) {
      const control = icon.closest('a, button');
      if (control && shows(icon) && !inNeighbour(icon))
        add(
          control.getAttribute('aria-label') ?? control.textContent,
          icon,
          icon.getBoundingClientRect(),
        );
    }

    found.forEach((one, index) => {
      for (const other of found.slice(index + 1)) {
        if (one.owner === other.owner && (one.icon || other.icon)) continue;
        if (Boolean(one.fixed) !== Boolean(other.fixed)) continue;
        const across =
          Math.min(one.box.right, other.box.right) - Math.max(one.box.left, other.box.left);
        const down =
          Math.min(one.box.bottom, other.box.bottom) - Math.max(one.box.top, other.box.top);
        if (across > slack && down > slack) broken.push(`${one.name} over ${other.name}`);
      }
    });
    if (found.length === 0) broken.push('no label found');
    const { scrollWidth } = document.documentElement;
    if (scrollWidth > screenWidth) broken.push(`the page is ${String(scrollWidth)} px wide`);
    return [...new Set(broken)];
  }, width);
