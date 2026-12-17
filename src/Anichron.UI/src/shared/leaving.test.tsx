import { renderHook } from '@testing-library/react';
import type { ReactNode } from 'react';
import { describe, expect, it } from 'vitest';
import {
  createReturns,
  leavingMotion,
  type Returns,
  ReturnsContext,
  useOuterReturns,
  useReturning,
} from './leaving';

function within(returns: Returns) {
  return ({ children }: { children: ReactNode }) => (
    <ReturnsContext value={returns}>{children}</ReturnsContext>
  );
}

describe('createReturns', () => {
  it('counts an id as returning only once it has left', () => {
    const returns = createReturns();
    expect(returns.returning('a')).toBe(false);

    returns.left('a');

    expect(returns.returning('a')).toBe(true);
    expect(returns.returning('b')).toBe(false);
  });
});

describe('useOuterReturns', () => {
  it('keeps returns of its own outside another list', () => {
    const first = renderHook(() => useOuterReturns());
    const second = renderHook(() => useOuterReturns());
    first.result.current.returns.left('a');

    expect(first.result.current.outer).toBe(true);
    expect(first.result.current.returns.returning('a')).toBe(true);
    expect(second.result.current.returns.returning('a')).toBe(false);
  });

  it('shares the returns of the list it is in', () => {
    const parent = createReturns();
    const { result } = renderHook(() => useOuterReturns(), { wrapper: within(parent) });

    expect(result.current.outer).toBe(false);
    expect(result.current.returns).toBe(parent);
  });
});

describe('useReturning', () => {
  it('counts a new id as new, and an id that left as returning', () => {
    const wrapper = within(createReturns());
    const first = renderHook(({ present }) => useReturning('a', present), {
      wrapper,
      initialProps: { present: true },
    });
    expect(first.result.current).toBe(false);

    first.rerender({ present: false });
    first.unmount();

    expect(renderHook(() => useReturning('a', true), { wrapper }).result.current).toBe(true);
    expect(renderHook(() => useReturning('b', true), { wrapper }).result.current).toBe(false);
  });

  it('does not count a present id as gone', () => {
    const wrapper = within(createReturns());
    const first = renderHook(() => useReturning('a', true), { wrapper });
    first.rerender();
    first.unmount();

    expect(renderHook(() => useReturning('a', true), { wrapper }).result.current).toBe(false);
  });

  it('counts nothing as returning outside a list', () => {
    const { result, rerender } = renderHook(({ present }) => useReturning('a', present), {
      initialProps: { present: true },
    });
    rerender({ present: false });

    expect(result.current).toBe(false);
  });

  it('decides once, on mount', () => {
    const returns = createReturns();
    const { result, rerender } = renderHook(() => useReturning('a', true), {
      wrapper: within(returns),
    });

    returns.left('a');
    rerender();

    expect(result.current).toBe(false);
  });
});

describe('leavingMotion', () => {
  const reflow = { duration: 0.25, ease: [0.2, 0, 0, 1] };

  it('shrinks away, then closes the gap, and grows a new item in only after the gap opens', () => {
    expect(leavingMotion(false, true)).toEqual({
      layout: 'position',
      initial: false,
      animate: { opacity: 1, scale: 1, transition: { ...reflow, delay: 0.25 } },
      exit: { opacity: 0, scale: 0.6, transition: { duration: 0.12, ease: [0.4, 0, 1, 1] } },
      transition: { layout: reflow },
      inert: false,
    });
  });

  it('grows a returning item from shrunk', () => {
    expect(leavingMotion(true, true).initial).toEqual({ opacity: 0, scale: 0.6 });
  });

  it('makes a leaving item inert', () => {
    expect(leavingMotion(false, false).inert).toBe(true);
  });
});
