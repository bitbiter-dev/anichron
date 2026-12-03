import { InfiniteQueryObserver, QueryClient } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { forwardRef } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { watchedMargins } from '../test/intersections';
import { createPaging } from './paging';

interface Page {
  items: string[];
  next: string | null;
}

function createStore(first?: Page) {
  const client = new QueryClient();
  const asked: (string | null)[] = [];
  if (first) client.setQueryData(['paging'], { pages: [first], pageParams: [null] });
  const observer = new InfiniteQueryObserver(client, {
    queryKey: ['paging'],
    queryFn: ({ pageParam }): Page => {
      asked.push(pageParam);
      return { items: [], next: null };
    },
    initialPageParam: null as string | null,
    getNextPageParam: (last: Page) => last.next,
    enabled: false,
  });
  return { observer, asked, paging: createPaging(observer, (id: string) => id) };
}

const createSentinel = () => createStore().paging.attach;

describe('the store', () => {
  it('stops following the query and its listeners once unsubscribed', () => {
    const { observer, paging } = createStore();
    const listener = vi.fn();
    const unsubscribe = paging.subscribe(listener);
    expect(observer.hasListeners()).toBe(true);

    unsubscribe();
    paging.drop(['a']);

    expect(observer.hasListeners()).toBe(false);
    expect(listener).not.toHaveBeenCalled();
  });

  it('asks for nothing before the sentinel first reports', () => {
    const { asked, paging } = createStore({ items: ['a', 'b', 'c', 'd', 'e'], next: 'page1' });

    paging.open(0);

    expect(asked).toEqual([]);
  });
});

const Forwarding = forwardRef<HTMLDivElement>(function Forwarding(_, ref) {
  return <div ref={ref} />;
});

describe('the sentinel', () => {
  it('stops being watched once it is detached', () => {
    const { unmount } = render(<div ref={createSentinel()} />);
    expect(watchedMargins()).toHaveLength(1);

    unmount();

    expect(watchedMargins()).toEqual([]);
  });

  it('stops being watched when detached through a forwarded ref', () => {
    const { unmount } = render(<Forwarding ref={createSentinel()} />);
    expect(watchedMargins()).toHaveLength(1);

    unmount();

    expect(watchedMargins()).toEqual([]);
  });
});
