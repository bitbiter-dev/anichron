import { describe, it, expect } from 'vitest';
import { advance } from '../test/time';
import { focusOnMount } from './focus';

describe('focusOnMount', () => {
  it('does not call focus synchronously', () => {
    const focus = { called: false };
    const el = {
      focus: () => {
        focus.called = true;
      },
    } as unknown as HTMLElement;
    focusOnMount(el);
    expect(focus.called).toBe(false);
  });

  it('calls focus after a setTimeout(0) tick', async () => {
    const calls: { preventScroll: boolean }[] = [];
    const el = {
      focus: (opts: { preventScroll: boolean }) => {
        calls.push(opts);
      },
    } as unknown as HTMLElement;
    focusOnMount(el);
    await advance(1);
    expect(calls).toHaveLength(1);
    expect(calls[0]).toEqual({ preventScroll: true });
  });
});
