import { useLocation, useRouter } from '@tanstack/react-router';
import type { MouseEvent } from 'react';
import { opensElsewhere } from '../shared/opens-elsewhere';
import type { BarItem } from './bar-items';

export type TabDestination = Pick<BarItem, 'to' | 'search'>;

export function useTabGo(tabs: readonly Pick<BarItem, 'to' | 'pushes'>[]) {
  const router = useRouter();
  const { back } = router.options.context;
  const pathname = useLocation({ select: (location) => location.pathname });
  const pushing = tabs.some(({ to, pushes }) => pushes && to === pathname);
  const go = ({ to, search }: TabDestination) => {
    if (pushing) void router.navigate({ to, search });
    else if (pathname !== to) back.to(to, router.buildLocation({ to, search }).href);
  };
  const tap = (tab: TabDestination) => (event: MouseEvent) => {
    if (opensElsewhere(event) || pushing) return;
    event.preventDefault();
    go(tab);
  };
  return { go, tap };
}
