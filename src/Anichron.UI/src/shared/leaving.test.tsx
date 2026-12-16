import { renderHook } from '@testing-library/react';
import type { ReactNode } from 'react';
import { describe, expect, it } from 'vitest';
import {
  createReturns,
  type Returns,
  ReturnsContext,
  useEntering,
  useOuterReturns,
} from './leaving';

const from = { scale: 0.6 };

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

describe('useEntering', () => {
  it('enters a new id as it is, and an id that left from where it came back', () => {
    const wrapper = within(createReturns());
    const first = renderHook(({ present }) => useEntering('a', from, present), {
      wrapper,
      initialProps: { present: true },
    });
    expect(first.result.current).toBe(false);

    first.rerender({ present: false });
    first.unmount();

    expect(renderHook(() => useEntering('a', from, true), { wrapper }).result.current).toBe(from);
    expect(renderHook(() => useEntering('b', from, true), { wrapper }).result.current).toBe(false);
  });

  it('does not count a present id as gone', () => {
    const wrapper = within(createReturns());
    const first = renderHook(() => useEntering('a', from, true), { wrapper });
    first.rerender();
    first.unmount();

    expect(renderHook(() => useEntering('a', from, true), { wrapper }).result.current).toBe(false);
  });

  it('decides once, on mount', () => {
    const returns = createReturns();
    const { result, rerender } = renderHook(() => useEntering('a', from, true), {
      wrapper: within(returns),
    });

    returns.left('a');
    rerender();

    expect(result.current).toBe(false);
  });
});
