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
  forgetUser,
  type Asked,
  type Field,
} from './users';

export function useUserChanges(user: AdminUserDetail) {
  const { api, queryClient, back } = useRouter().options.context;
  const change = useMutation({
    mutationFn: (to: UserChange) => api.users.change(user.id, to),
    onSuccess: (saved) => {
      if (saved) changed(queryClient, user, saved);
      else forgetUser(queryClient, user.id);
    },
  });
  const remove = useMutation({
    mutationFn: () => api.users.remove(user.id),
    onSuccess: (removed) => {
      if (!removed) {
        forgetUser(queryClient, user.id);
        return;
      }
      dropFromList(queryClient, user.id);
      back.to('/admin/users');
    },
  });
  const passwordReset = useMutation({
    mutationFn: () => api.users.reset(user.id),
    onSuccess: (answer) => {
      if (!answer) forgetUser(queryClient, user.id);
    },
  });

  function clearAll() {
    change.reset();
    remove.reset();
    passwordReset.reset();
  }

  function send(to: UserChange) {
    clearAll();
    change.mutate(to);
  }

  function confirm(question: Asked) {
    if (question === 'delete' || question === 'reset') {
      clearAll();
      (question === 'delete' ? remove : passwordReset).mutate();
      return;
    }
    send(confirmedChange(question));
  }

  const { ask, confirmation } = useConfirmation((asked: Asked) => askingOf(asked, user), confirm);

  return {
    busy: change.isPending || remove.isPending || passwordReset.isPending,
    failure: changeFailure(change.error ?? remove.error ?? passwordReset.error),
    flip(field: Field, value: boolean) {
      if (asks(field, value)) ask(field);
      else send({ [field]: value });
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
