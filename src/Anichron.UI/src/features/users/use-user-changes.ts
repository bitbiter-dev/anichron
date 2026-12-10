import { useMutation } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { AdminUserDetail, UserChange } from '../../api/users';
import { useConfirmation } from '../../shared/use-confirmation';
import {
  askingOf,
  asks,
  changed,
  changeFailure,
  confirmedChange,
  dropFromList,
  thenOrForget,
  type Asked,
  type Field,
} from './users';

export function useUserChanges(user: AdminUserDetail) {
  const { api, queryClient, back } = useRouter().options.context;
  const change = useMutation({
    mutationFn: (to: UserChange) => api.users.change(user.id, to),
    onSuccess: thenOrForget(queryClient, user.id, (saved) => {
      changed(queryClient, user, saved);
    }),
  });
  const remove = useMutation({
    mutationFn: () => api.users.remove(user.id),
    onSuccess: thenOrForget(queryClient, user.id, () => {
      dropFromList(queryClient, user.id);
      back.to('/admin/users');
    }),
  });
  const passwordReset = useMutation({
    mutationFn: () => api.users.reset(user.id),
    onSuccess: thenOrForget(queryClient, user.id, () => undefined),
  });
  const mutations = [change, remove, passwordReset];
  const confirmed: Record<Asked, () => void> = {
    isAdmin: () => {
      change.mutate(confirmedChange('isAdmin'));
    },
    isDisabled: () => {
      change.mutate(confirmedChange('isDisabled'));
    },
    delete: () => {
      remove.mutate();
    },
    reset: () => {
      passwordReset.mutate();
    },
  };

  function clearAll() {
    for (const mutation of mutations) mutation.reset();
  }

  function confirm(question: Asked) {
    clearAll();
    confirmed[question]();
  }

  const { ask, confirmation } = useConfirmation((asked: Asked) => askingOf(asked, user), confirm);

  return {
    busy: mutations.some((mutation) => mutation.isPending),
    failure: changeFailure(mutations.find((mutation) => mutation.error)?.error ?? null),
    flip(field: Field, value: boolean) {
      if (asks(field, value)) {
        ask(field);
        return;
      }
      clearAll();
      change.mutate({ [field]: value });
    },
    askDelete: () => {
      ask('delete');
    },
    askReset: () => {
      ask('reset');
    },
    temporary: passwordReset.data && {
      password: passwordReset.data.temporaryPassword,
      done: passwordReset.reset,
    },
    confirmation,
  };
}
