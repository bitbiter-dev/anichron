import { useQuery } from '@tanstack/react-query';
import { storageConfigsQuery } from '../../api/admin/storage-configs';
import { pollWhileStopping } from './user/storage';
import { useAdminContext } from './use-admin-context';

export function useConfigs() {
  const { api } = useAdminContext();
  return useQuery({
    ...storageConfigsQuery(api.storageConfigs),
    refetchInterval: pollWhileStopping,
  });
}
