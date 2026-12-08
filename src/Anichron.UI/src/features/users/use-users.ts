import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { User } from '../../api/session';
import { useUser } from '../../shared/use-user';
import { usersQuery } from '../../api/users';
import { failureOf, rowOf } from './users';

export function useUsers() {
  const { api } = useRouter().options.context;
  const query = useQuery(usersQuery(api.users));
  const viewerId = (useUser() as User).id;
  return {
    rows: (query.data ?? []).map((user) => rowOf(user, viewerId)),
    loading: query.isPending,
    failure: query.data ? undefined : failureOf(query),
    retry: () => void query.refetch(),
  };
}
