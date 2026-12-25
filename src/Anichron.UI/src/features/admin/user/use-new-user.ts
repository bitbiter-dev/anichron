import { useBlocker, useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { z } from 'zod/mini';
import type { ValidationCode } from '../../../api/problem';
import type { CreatedUser } from '../../../api/admin/users';
import type { Messages } from '../../../shared/messages';
import { useProblemForm } from '../../../shared/use-problem-form';
import { useAdminContext } from '../use-admin-context';

function newUserSchema() {
  const required = z.minLength(1, { error: 'required' satisfies ValidationCode });
  return z.object({
    username: z.string().check(required),
    email: z.string().check(required),
    isAdmin: z.boolean(),
  });
}

function newUserMessages(): Messages {
  return new Map([
    ['invalid_username', 'users.new.errors.invalidUsername'],
    ['invalid_email', 'users.new.errors.invalidEmail'],
    ['username_taken', 'users.new.errors.usernameTaken'],
    ['email_taken', 'users.new.errors.emailTaken'],
  ]);
}

export type NewUserScreen = ReturnType<typeof useNewUser>;

export function useNewUser() {
  const router = useRouter();
  const { api } = useAdminContext();
  const [created, setCreated] = useState<CreatedUser>();
  const holding = created !== undefined;
  useBlocker({ shouldBlockFn: () => holding, enableBeforeUnload: holding });
  const form = useProblemForm({
    schema: newUserSchema(),
    defaultValues: { username: '', email: '', isAdmin: false },
    messages: newUserMessages(),
    submit: async (user) => {
      setCreated(await api.users.create(user));
    },
  });
  return {
    form,
    created,
    done: (id: string) =>
      void router.navigate({
        to: '/admin/users/$id',
        params: { id },
        replace: true,
        ignoreBlocker: true,
      }),
  };
}
