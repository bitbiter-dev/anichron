import { useQuery } from '@tanstack/react-query';
import { workersQuery } from '../../api/admin/workers';
import { pollEvery } from './work-queue/view';
import { useAdminContext } from './use-admin-context';

export function useWorkersQuery() {
  const { api } = useAdminContext();
  return useQuery({ ...workersQuery(api.workers), refetchInterval: pollEvery() });
}
