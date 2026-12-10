import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { actionFailure } from './messages';

interface HideToggleOptions {
  shown: number;
  drop: (ids: readonly string[]) => void;
  restore: (ids: readonly string[]) => void;
  close: () => void;
  saved?: () => void;
}

export function useHideToggle({ shown, drop, restore, close, saved }: HideToggleOptions) {
  const { api, toasts } = useRouter().options.context;

  function send(id: string, hidden: boolean, rollBack: () => void) {
    api.assets.interact(id, { hidden }).then(saved, (error: unknown) => {
      rollBack();
      toasts.show({ message: actionFailure(error, 'story.notSaved') });
    });
  }

  function undo(id: string, hidden: boolean) {
    restore([id]);
    send(id, !hidden, () => {
      drop([id]);
    });
  }

  return (id: string, hidden: boolean, message: ParseKeys) => {
    if (shown === 1) close();
    drop([id]);
    const key = toasts.show({
      message,
      action: {
        label: 'story.undo',
        onAction: () => {
          undo(id, hidden);
        },
      },
    });
    send(id, hidden, () => {
      toasts.close(key);
      restore([id]);
    });
  };
}
