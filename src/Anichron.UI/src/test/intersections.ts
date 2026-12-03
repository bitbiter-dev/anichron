import { act } from '@testing-library/react';

let intersecting = false;
let watching: FakeIntersectionObserver[] = [];

class FakeIntersectionObserver implements IntersectionObserver {
  readonly root = null;
  readonly rootMargin: string;
  readonly scrollMargin = '0px';
  readonly thresholds = [0];
  private targets: Element[] = [];
  private readonly report: IntersectionObserverCallback;

  constructor(report: IntersectionObserverCallback, options: IntersectionObserverInit = {}) {
    this.report = report;
    this.rootMargin = options.rootMargin ?? '0px';
  }

  observe(target: Element) {
    this.targets.push(target);
    if (!watching.includes(this)) watching.push(this);
    this.send(target);
  }

  unobserve(target: Element) {
    this.targets = this.targets.filter((other) => other !== target);
    if (this.targets.length === 0) this.disconnect();
  }

  disconnect() {
    this.targets = [];
    watching = watching.filter((other) => other !== this);
  }

  takeRecords() {
    return [];
  }

  send(target: Element) {
    const entry = { target, isIntersecting: intersecting } as IntersectionObserverEntry;
    this.report([entry], this);
  }

  sendAll() {
    for (const target of this.targets) this.send(target);
  }
}

export function installIntersections() {
  Object.defineProperty(window, 'IntersectionObserver', {
    value: FakeIntersectionObserver,
    configurable: true,
    writable: true,
  });
}

export function resetIntersections() {
  intersecting = false;
  watching = [];
}

export function intoView() {
  intersecting = true;
  act(() => {
    for (const observer of [...watching]) observer.sendAll();
  });
}

export function outOfViewFromNow() {
  intersecting = false;
}

export function watchedMargins() {
  return watching.map((observer) => observer.rootMargin);
}
