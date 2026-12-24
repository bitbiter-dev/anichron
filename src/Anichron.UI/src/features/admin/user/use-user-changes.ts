import { useMutation } from '@tanstack/react-query';
import type { AdminUserDetail, UserChange } from '../../../api/admin/users';
import { useConfirmation } from '../../../shared/use-confirmation';
import { useHeld } from '../../../shared/use-held';
import {
  askingOf,
  asks,
  changed,
  changeFailure,
  confirmedChange,
  dropFromList,
  forgetIfGone,
  reread,
  type Asked,
  type Field,
} from './users';
import { useAdminContext } from '../use-admin-context';

export function useUserChanges(user: AdminUserDetail) {
  const { api, queryClient, back } = useAdminContext();
  const change = useMutation({
    mutationFn: (to: UserChange) => api.users.change(user.id, to),
    onSuccess: forgetIfGone(queryClient, user.id, (saved) => {
      changed(queryClient, user, saved);
    }),
  });
  const remove = useMutation({
    mutationFn: () => api.users.remove(user.id),
    onSuccess: forgetIfGone(queryClient, user.id, () => {
      dropFromList(queryClient, user.id);
      void reread(queryClient);
      back.to('/admin');
    }),
    onError: () => reread(queryClient),
  });
  const passwordReset = useMutation({
    mutationFn: () => api.users.reset(user.id),
    onSuccess: forgetIfGone(queryClient, user.id),
  });
  const mutations = [change, remove, passwordReset];
  const questions: Record<Asked, { alert: boolean; confirmed: () => void }> = {
    isAdmin: {
      alert: false,
      confirmed: () => {
        change.mutate(confirmedChange('isAdmin'));
      },
    },
    isDisabled: {
      alert: false,
      confirmed: () => {
        change.mutate(confirmedChange('isDisabled'));
      },
    },
    delete: {
      alert: true,
      confirmed: () => {
        remove.mutate();
      },
    },
    reset: {
      alert: true,
      confirmed: () => {
        passwordReset.mutate();
      },
    },
  };

  function clearAll() {
    for (const mutation of mutations) mutation.reset();
  }

  function confirm(question: Asked) {
    clearAll();
    questions[question].confirmed();
  }

  const { ask, confirmation } = useConfirmation(
    (asked: Asked) => askingOf(asked, user, questions[asked].alert),
    confirm,
  );

  const temporary = useHeld(passwordReset.data?.temporaryPassword);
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
    temporary: temporary.shown && {
      password: temporary.shown,
      isOpen: temporary.isOpen,
      done: passwordReset.reset,
    },
    confirmation,
  };
}
