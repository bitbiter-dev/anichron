import type { ParseKeys } from 'i18next';
import { useDialog } from './use-dialog';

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
  closesWith?: boolean,
) {
  const { isOpen, shown, open, close } = useDialog<Question>(closesWith);
  return {
    ask: open,
    confirmation: shown === undefined ? undefined : confirmationOf(shown),
  };

  function confirmationOf(asked: Question) {
    const { prefix, alert, values } = askingOf(asked);
    return {
      ...keysOf(prefix),
      isOpen,
      alert,
      values,
      confirm: () => {
        close();
        onConfirm(asked);
      },
      cancel: close,
    };
  }
}

export type Confirmation = NonNullable<ReturnType<typeof useConfirmation>['confirmation']>;
