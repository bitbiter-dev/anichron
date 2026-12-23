import { zodResolver } from '@hookform/resolvers/zod';
import { type DefaultValues, type Path, useForm } from 'react-hook-form';
import type { ParseKeys } from 'i18next';
import { useState } from 'react';
import type { z } from 'zod/mini';
import { fieldCodes, problemOf, type ErrorCode, type Problem } from '../api/problem';
import { messageKey, type Messages } from './messages';
import { useCountdown } from './use-countdown';

type Field<S extends z.ZodMiniObject> = keyof z.infer<S> & string;

interface ProblemFormOptions<S extends z.ZodMiniObject> {
  schema: S;
  defaultValues: DefaultValues<z.input<S>>;
  messages: Messages;
  counted?: Messages;
  submit: (values: z.infer<S>) => Promise<void>;
  sentFields?: readonly Field<S>[];
}

export function useProblemForm<S extends z.ZodMiniObject>({
  schema,
  defaultValues,
  messages,
  counted = new Map(),
  submit,
  sentFields = Object.keys(schema.shape),
}: ProblemFormOptions<S>) {
  const countdown = useCountdown(0);
  const [problem, setProblem] = useState<Problem>();
  const { control, handleSubmit, setError, formState } = useForm({
    resolver: zodResolver(schema),
    defaultValues,
  });

  const onSubmit = handleSubmit(async (values) => {
    const problem = await submit(values).then(() => undefined, problemOf);
    setProblem(problem);
    if (!problem) return;
    const onFields = fieldCodes(problem, sentFields);
    for (const [field, code] of onFields) setError(field as Path<z.input<S>>, { message: code });
    if (onFields.length === 0) setError('root', { message: problem.code });
    countdown.start(problem.retryAfterSeconds);
  });

  const { errors, isSubmitting } = formState;
  const triesLeft = problem?.triesLeft;
  const countedKey = (code: string | undefined) =>
    triesLeft === undefined ? undefined : counted.get(code as ErrorCode);
  const message = (code: string | undefined) => countedKey(code) ?? messageKey(code, messages);
  const count = (code: string | undefined) => (countedKey(code) ? triesLeft : undefined);
  const fieldCode = (field: Field<S>) => errors[field]?.message as string | undefined;
  return {
    control,
    onSubmit,
    formError: errors.root && message(errors.root.message),
    formCount: count(errors.root?.message),
    fieldError: (field: Field<S>): ParseKeys | undefined =>
      errors[field] && message(fieldCode(field)),
    fieldCount: (field: Field<S>) => count(fieldCode(field)),
    retryIn: countdown.remaining,
    blocked: isSubmitting || countdown.remaining > 0,
  };
}
