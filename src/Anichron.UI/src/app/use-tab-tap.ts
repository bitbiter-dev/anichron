import { useLocation, useRouter } from '@tanstack/react-router';
import type { MouseEvent } from 'react';
import { opensElsewhere } from '../shared/opens-elsewhere';
import type { useBarItems } from './bar-items';

type BarItem = ReturnType<typeof useBarItems>[number];

type Tab = Pick<BarItem, 'to' | 'search'>;

export function useTabTap(tabs: readonly Pick<BarItem, 'to' | 'pushes'>[]) {
  const router = useRouter();
  const { back } = router.options.context;
  const pathname = useLocation({ select: (location) => location.pathname });
  const pushing = tabs.some(({ to, pushes }) => pushes && to === pathname);
  return ({ to, search }: Tab) =>
    (event: MouseEvent) => {
      if (opensElsewhere(event) || pushing) return;
      event.preventDefault();
      if (pathname !== to) back.to(to, router.buildLocation({ to, search }).href);
    };
}
