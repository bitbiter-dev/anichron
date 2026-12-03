import { InfiniteQueryObserver, QueryClient } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { forwardRef } from 'react';
import { describe, expect, it } from 'vitest';
import { watchedMargins } from '../test/intersections';
import { createPaging } from './paging';

interface Page {
  items: string[];
  next: string | null;
}

function createSentinel() {
  const observer = new InfiniteQueryObserver(new QueryClient(), {
    queryKey: ['paging'],
    queryFn: (): Page => ({ items: [], next: null }),
    initialPageParam: null as string | null,
    getNextPageParam: (last: Page) => last.next,
    enabled: false,
  });
  return createPaging(observer, (id: string) => id).attach;
}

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
