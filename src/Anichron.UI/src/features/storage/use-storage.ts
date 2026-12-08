import { useMutation, useQuery } from '@tanstack/react-query';
import { getRouteApi, useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { StorageConfig } from '../../api/storage-configs';
import { storageConfigsKey, storageConfigsQuery } from '../../api/storage-configs';
import { loadFailure } from '../../shared/failure';
import {
  actFailure,
  asks,
  confirmationOf,
  groupsOf,
  pollWhileStopping,
  run,
  type Action,
  type Asked,
} from './storage';

interface Question {
  asked: Asked;
  config: StorageConfig;
}

export function useStorage() {
  const { api, queryClient } = useRouter().options.context;
  const { user } = getRouteApi('/signed-in/shell/admin/admin/storage').useSearch();
  const query = useQuery({
    ...storageConfigsQuery(api.storageConfigs, user),
    refetchInterval: pollWhileStopping,
  });
  const [question, setQuestion] = useState<Question>();
  const act = useMutation({
    mutationFn: ({ action, id }: { action: Action; id: string }) =>
      run(api.storageConfigs, action, id),
    onSettled: () => queryClient.invalidateQueries({ queryKey: storageConfigsKey() }),
  });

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
      if (asks(action)) setQuestion({ asked: action, config });
      else act.mutate({ action, id: config.id });
    },
    confirmation: question && {
      ...confirmationOf(question.asked, question.config),
      confirm: () => {
        setQuestion(undefined);
        act.mutate({ action: question.asked, id: question.config.id });
      },
      cancel: () => {
        setQuestion(undefined);
      },
    },
  };
}

export type StorageScreen = ReturnType<typeof useStorage>;
