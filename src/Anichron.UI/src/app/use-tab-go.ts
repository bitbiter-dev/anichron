import { useLocation, useRouter } from '@tanstack/react-router';
import type { MouseEvent } from 'react';
import { opensElsewhere } from '../shared/opens-elsewhere';
import type { useBarItems } from './bar-items';

type BarItem = ReturnType<typeof useBarItems>[number];

export type TabPlace = Pick<BarItem, 'to' | 'search'>;

export function useTabGo(tabs: readonly Pick<BarItem, 'to' | 'pushes'>[]) {
  const router = useRouter();
  const { back } = router.options.context;
  const pathname = useLocation({ select: (location) => location.pathname });
  const pushing = tabs.some(({ to, pushes }) => pushes && to === pathname);
  const go = ({ to, search }: TabPlace) => {
    if (pushing) void router.navigate({ to, search });
    else if (pathname !== to) back.to(to, router.buildLocation({ to, search }).href);
  };
  const tap = (tab: TabPlace) => (event: MouseEvent) => {
    if (opensElsewhere(event) || pushing) return;
    event.preventDefault();
    go(tab);
  };
  return { go, tap };
}
