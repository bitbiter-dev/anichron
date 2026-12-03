import { CalendarHeart, Settings, ShieldUser } from 'lucide-react';
import { useUser } from '../shared/use-user';
import { useLastHomeSearch } from './use-last-home-search';

export function useBarItems() {
  const items = [
    { to: '/', search: useLastHomeSearch(), label: 'shell.today', icon: CalendarHeart },
    { to: '/settings', search: {}, label: 'shell.settings', icon: Settings },
    { to: '/admin', search: {}, label: 'shell.admin', icon: ShieldUser },
  ] as const;
  return useUser()?.isAdmin ? items : items.slice(0, -1);
}
