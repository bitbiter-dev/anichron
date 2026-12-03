import { CalendarHeart, Settings, ShieldUser } from 'lucide-react';
import type { User } from '../api/session';
import { useUser } from '../shared/use-user';
import { useLastHomeSearch } from './use-last-home-search';

export function useBarItems() {
  const { isAdmin } = useUser() as User;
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
  return items.filter(({ shown }) => shown);
}
