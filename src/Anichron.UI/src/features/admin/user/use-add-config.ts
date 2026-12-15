import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { storageConfigsKey } from '../../../api/storage-configs';
import { usersQuery } from '../../../api/users';
import { loadFailure } from '../../../shared/failure';
import { useProblemForm } from '../../../shared/use-problem-form';
import { addMessages, addSchema } from './storage';

export function useAddConfig(owner: string | undefined) {
  const { api, queryClient } = useRouter().options.context;
  const users = useQuery(usersQuery(api.users));
  const form = useProblemForm({
    schema: addSchema(),
    defaultValues: { userId: owner ?? '', rootPath: '' },
    messages: addMessages(),
    submit: async (config) => {
      await api.storageConfigs.add(config);
      form.clear('rootPath');
      await queryClient.invalidateQueries({ queryKey: storageConfigsKey() });
    },
  });
  return {
    form,
    owners: (users.data ?? []).map((user) => ({ id: user.id, text: user.username })),
    locked: owner !== undefined,
    ownersFailure: loadFailure(users.error, 'storage.add.ownersFailed'),
    retryOwners: () => void users.refetch(),
  };
}

export type AddConfigScreen = ReturnType<typeof useAddConfig>;
