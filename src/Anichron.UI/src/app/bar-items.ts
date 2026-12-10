import { CalendarHeart, Settings, ShieldUser } from 'lucide-react';
import { useSignedInUser } from '../shared/use-user';
import { useLitTab } from './lit-tab';
import { useLastHomeSearch } from './use-last-home-search';

export function useBarItems() {
  const { isAdmin } = useSignedInUser();
  const items = [
    {
      to: '/',
      search: useLastHomeSearch(),
      label: 'shell.today',
      icon: CalendarHeart,
      shown: true,
    },
    { to: '/settings', search: {}, label: 'shell.settings', icon: Settings, shown: true },
    { to: '/admin', search: {}, label: 'shell.admin', icon: ShieldUser, shown: isAdmin },
  ] as const;
  const visible = items.filter(({ shown }) => shown);
  const lit = useLitTab(visible.map(({ to }) => to));
  return visible.map((item) => ({
    ...item,
    current: item.to === lit ? ('page' as const) : undefined,
  }));
}
