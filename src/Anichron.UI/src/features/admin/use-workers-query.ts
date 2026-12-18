import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { workersQuery } from '../../api/workers';
import { pollEvery } from './work-queue/view';

export function useWorkersQuery() {
  const { api } = useRouter().options.context;
  return useQuery({ ...workersQuery(api.workers), refetchInterval: pollEvery() });
}
