import { useLocation, useRouter } from '@tanstack/react-router';
import type { MouseEvent } from 'react';
import { opensElsewhere } from '../shared/opens-elsewhere';
import type { useBarItems } from './bar-items';

type Tab = Pick<ReturnType<typeof useBarItems>[number], 'to' | 'search'>;

export function useTabTap() {
  const router = useRouter();
  const { back } = router.options.context;
  const pathname = useLocation({ select: (location) => location.pathname });
  return ({ to, search }: Tab) =>
    (event: MouseEvent) => {
      if (opensElsewhere(event) || pathname === '/') return;
      event.preventDefault();
      if (pathname !== to) back.to(to, router.buildLocation({ to, search }).href);
    };
}
