import { Outlet } from '@tanstack/react-router';
import { useUser } from '../shared/use-user';
import { BusyPage } from '../shared/ui/CentredPage';

export function SignedIn() {
  const user = useUser();
  return user ? <Outlet key={user.id} /> : <BusyPage />;
}
