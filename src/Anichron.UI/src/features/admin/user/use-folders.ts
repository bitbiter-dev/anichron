import { useMutation } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { type StorageConfig, storageConfigsKey } from '../../../api/storage-configs';
import { useOpenRow } from '../../../shared/use-swipe-row';
import { useConfirmation } from '../../../shared/use-confirmation';
import { actFailure, actionOf, askingOf, type Action, type Prompt } from './storage';

interface Question {
  prompt: Prompt;
  action: Action;
  config: StorageConfig;
}

export function useFolders() {
  const { api, queryClient } = useRouter().options.context;
  const swiped = useOpenRow();
  const act = useMutation({
    mutationFn: ({ action, id }: { action: Action; id: string }) =>
      actionOf(action).send(api.storageConfigs, id),
    onSettled: () => queryClient.invalidateQueries({ queryKey: storageConfigsKey() }),
  });
  const { ask, confirmation } = useConfirmation(
    (question: Question) => askingOf(question.prompt, question.config),
    ({ action, config }: Question) => {
      act.mutate({ action, id: config.id });
    },
  );

  const [adding, setAdding] = useState(false);
  const [openings, setOpenings] = useState(0);

  return {
    adding: {
      isOpen: adding,
      openings,
      open: () => {
        // Stryker disable next-line ArithmeticOperator
        setOpenings(openings + 1);
        setAdding(true);
      },
      close: () => {
        setAdding(false);
      },
    },
    swiped,
    busy: act.isPending,
    failure: actFailure(act.error, act.data),
    press(action: Action, config: StorageConfig) {
      const { prompt } = actionOf(action);
      if (prompt) ask({ prompt, action, config });
      else act.mutate({ action, id: config.id });
    },
    confirmation,
  };
}

export type FoldersScreen = ReturnType<typeof useFolders>;
