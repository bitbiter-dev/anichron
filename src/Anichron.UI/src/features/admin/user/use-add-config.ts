import { useRouter } from '@tanstack/react-router';
import type { BaseSyntheticEvent } from 'react';
import { storageConfigsKey } from '../../../api/storage-configs';
import { whileOpen } from '../../../shared/use-dialog';
import { useProblemForm } from '../../../shared/use-problem-form';
import { addMessages, addSchema } from './storage';

export function useAddConfig(owner: string, isOpen: boolean, added: () => void) {
  const { api, queryClient } = useRouter().options.context;
  const form = useProblemForm({
    schema: addSchema(),
    defaultValues: { userId: owner, rootPath: '' },
    messages: addMessages(),
    submit: async (config) => {
      await api.storageConfigs.add(config);
      await queryClient.invalidateQueries({ queryKey: storageConfigsKey() });
      added();
    },
  });
  return {
    ...form,
    onSubmit: async (event?: BaseSyntheticEvent) => {
      event?.preventDefault();
      await whileOpen(isOpen, form.onSubmit)(event);
    },
  };
}
