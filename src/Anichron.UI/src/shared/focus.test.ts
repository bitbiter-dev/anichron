import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { focusOnMount } from './focus';

describe('focusOnMount', () => {
  let rafCallback: FrameRequestCallback | undefined;

  beforeEach(() => {
    rafCallback = undefined;
    vi.stubGlobal(
      'requestAnimationFrame',
      vi.fn((cb: FrameRequestCallback) => {
        rafCallback = cb;
        return 0;
      }),
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('does not call focus synchronously', () => {
    const focus = vi.fn();
    const el = { focus } as unknown as HTMLElement;
    focusOnMount(el);
    expect(focus).not.toHaveBeenCalled();
  });

  it('calls focus inside requestAnimationFrame', () => {
    const focus = vi.fn();
    const el = { focus } as unknown as HTMLElement;
    focusOnMount(el);
    expect(requestAnimationFrame).toHaveBeenCalledOnce();
    if (rafCallback === undefined) throw new Error('rAF callback not captured');
    rafCallback(0);
    expect(focus).toHaveBeenCalledOnce();
    expect(focus).toHaveBeenCalledWith({ preventScroll: true });
  });
});
