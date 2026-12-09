import type { ParseKeys } from 'i18next';
import { useState } from 'react';

type PrefixOf<K, Part extends string> = K extends `${infer Prefix}.${Part}` ? Prefix : never;

export type ConfirmPrefix = PrefixOf<ParseKeys, 'title'> &
  PrefixOf<ParseKeys, 'body'> &
  PrefixOf<ParseKeys, 'action'>;

export interface Asking {
  prefix: ConfirmPrefix;
  alert: boolean;
  values: Record<string, string | number>;
}

function keysOf(prefix: ConfirmPrefix) {
  return {
    title: `${prefix}.title`,
    body: `${prefix}.body`,
    action: `${prefix}.action`,
  } satisfies Record<string, ParseKeys>;
}

export function useConfirmation<Question>(
  askingOf: (question: Question) => Asking,
  onConfirm: (question: Question) => void,
) {
  const [question, setQuestion] = useState<Question>();
  return {
    ask: (asked: Question) => {
      setQuestion(asked);
    },
    confirmation: question === undefined ? undefined : confirmationOf(question),
  };

  function confirmationOf(asked: Question) {
    const { prefix, alert, values } = askingOf(asked);
    return {
      ...keysOf(prefix),
      alert,
      values,
      confirm: () => {
        setQuestion(undefined);
        onConfirm(asked);
      },
      cancel: () => {
        setQuestion(undefined);
      },
    };
  }
}

export type Confirmation = NonNullable<ReturnType<typeof useConfirmation>['confirmation']>;
