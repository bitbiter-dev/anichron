import { CalendarHeart, Settings, ShieldUser } from 'lucide-react';
import { useSignedInUser } from '../shared/use-user';
import { useLitTab } from './lit-tab';
import { useLastHomeSearch } from './use-last-home-search';

export type BarItem = ReturnType<typeof useBarItems>[number];

export function useBarItems() {
  const { isAdmin } = useSignedInUser();
  const items = [
    {
      to: '/',
      search: useLastHomeSearch(),
      label: 'shell.today',
      icon: CalendarHeart,
      shown: true,
      pushes: true,
    },
    {
      to: '/settings',
      search: {},
      label: 'shell.settings',
      icon: Settings,
      shown: true,
      pushes: false,
    },
    {
      to: '/admin',
      search: {},
      label: 'shell.admin',
      icon: ShieldUser,
      shown: isAdmin,
      pushes: false,
    },
  ] as const;
  const visible = items.filter(({ shown }) => shown);
  const lit = useLitTab(visible.map(({ to }) => to));
  return visible.map((item) => ({
    ...item,
    current: item.to === lit ? ('page' as const) : undefined,
  }));
}
