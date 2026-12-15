import { useMutation, useQuery } from '@tanstack/react-query';
import { getRouteApi, useRouter } from '@tanstack/react-router';
import type { StorageConfig } from '../../../api/storage-configs';
import {
  ownedConfigsQuery,
  storageConfigsKey,
  storageConfigsQuery,
} from '../../../api/storage-configs';
import { loadFailure } from '../../../shared/failure';
import { useConfirmation } from '../../../shared/use-confirmation';
import {
  actFailure,
  actionOf,
  askingOf,
  groupsOf,
  pollWhileStopping,
  type Action,
  type Prompt,
} from './storage';

interface Question {
  prompt: Prompt;
  action: Action;
  config: StorageConfig;
}

export function useStorage() {
  const { api, queryClient } = useRouter().options.context;
  const { user } = getRouteApi('/signed-in/shell/admin/admin/storage').useSearch();
  const { queryKey, queryFn } = user
    ? ownedConfigsQuery(api.storageConfigs, user)
    : storageConfigsQuery(api.storageConfigs);
  const query = useQuery({ queryKey, queryFn, refetchInterval: pollWhileStopping });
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

  return {
    owner: user,
    groups: groupsOf(query.data ?? []),
    empty: query.data?.length === 0,
    unknownOwner: query.data === null,
    loading: query.isPending,
    failure: loadFailure(query.error, 'storage.failed'),
    retry: () => void query.refetch(),
    busy: act.isPending,
    actFailure: actFailure(act.error, act.data),
    press(action: Action, config: StorageConfig) {
      const { prompt } = actionOf(action);
      if (prompt) ask({ prompt, action, config });
      else act.mutate({ action, id: config.id });
    },
    confirmation,
  };
}

export type StorageScreen = ReturnType<typeof useStorage>;
