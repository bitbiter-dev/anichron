import { onTestFinished } from 'vitest';

export function holdExits() {
  const { promise: finished, resolve: finish } = Promise.withResolvers<undefined>();
  Object.defineProperty(HTMLElement.prototype, 'getAnimations', {
    configurable: true,
    value(this: HTMLElement) {
      return this.hasAttribute('data-exiting') ? [{ playState: 'running', finished }] : [];
    },
  });
  onTestFinished(() => {
    delete (HTMLElement.prototype as Partial<HTMLElement>).getAnimations;
  });
  return {
    finish: () => {
      finish(undefined);
    },
  };
}
