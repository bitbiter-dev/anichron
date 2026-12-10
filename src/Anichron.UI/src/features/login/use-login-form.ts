import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { useState } from 'react';
import { z } from 'zod/mini';
import { problemOf, type ValidationCode } from '../../api/problem';
import { useProblemForm } from '../../shared/use-problem-form';
import { loginMessages } from './messages';

function loginSchema() {
  const required = z.minLength(1, { error: 'required' satisfies ValidationCode });
  return z.object({
    usernameOrEmail: z.string().check(z.trim(), required),
    password: z.string().check(required),
  });
}

function withTriesLeft(formError: ParseKeys | undefined, triesLeft: number | undefined) {
  return formError === 'login.errors.invalidCredentials' && triesLeft !== undefined
    ? 'login.errors.triesLeft'
    : formError;
}

export function useLoginForm() {
  const router = useRouter();
  const { api } = router.options.context;
  const [triesLeft, setTriesLeft] = useState<number>();
  const form = useProblemForm({
    schema: loginSchema(),
    defaultValues: { usernameOrEmail: '', password: '' },
    messages: loginMessages(),
    submit: async (values) => {
      await api.session.login(values).catch((error: unknown) => {
        setTriesLeft(problemOf(error).triesLeft);
        throw error;
      });
      await router.invalidate();
    },
  });
  return { ...form, formError: withTriesLeft(form.formError, triesLeft), count: triesLeft };
}
