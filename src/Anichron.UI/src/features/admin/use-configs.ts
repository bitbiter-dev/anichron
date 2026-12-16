import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { storageConfigsQuery } from '../../api/storage-configs';
import { pollWhileStopping } from './user/storage';

export function useConfigs() {
  const { api } = useRouter().options.context;
  return useQuery({
    ...storageConfigsQuery(api.storageConfigs),
    refetchInterval: pollWhileStopping,
  });
}
