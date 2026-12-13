import type { ParseKeys } from 'i18next';
import { actionFailure } from './messages';
import type { Toasts } from './toasts';

export function notSaved(error: unknown): ParseKeys {
  return actionFailure(error, 'story.notSaved');
}

export interface HideFlow {
  toasts: Pick<Toasts, 'show' | 'close'>;
  send: (hidden: boolean) => Promise<unknown>;
  drop: () => void;
  restore: () => void;
}

export function hideWithUndo(
  { toasts, send, drop, restore }: HideFlow,
  hidden: boolean,
  message: ParseKeys,
) {
  function save(value: boolean, rollBack: () => void) {
    send(value).catch((error: unknown) => {
      rollBack();
      toasts.show({ message: notSaved(error) });
    });
  }

  drop();
  const key = toasts.show({
    message,
    action: {
      label: 'story.undo',
      onAction: () => {
        restore();
        save(!hidden, drop);
      },
    },
  });
  save(hidden, () => {
    toasts.close(key);
    restore();
  });
}
