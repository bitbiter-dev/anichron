import { useRouter } from '@tanstack/react-router';
import { storageConfigsKey } from '../../../api/storage-configs';
import { useProblemForm } from '../../../shared/use-problem-form';
import { addMessages, addSchema } from './storage';

export function useAddConfig(owner: string, added: () => void) {
  const { api, queryClient } = useRouter().options.context;
  return useProblemForm({
    schema: addSchema(),
    defaultValues: { userId: owner, rootPath: '' },
    messages: addMessages(),
    submit: async (config) => {
      await api.storageConfigs.add(config);
      await queryClient.invalidateQueries({ queryKey: storageConfigsKey() });
      added();
    },
  });
}
