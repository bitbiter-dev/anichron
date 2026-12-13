import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { hideWithUndo } from './hide-flow';

interface HideToggleOptions {
  shown: number;
  drop: (ids: readonly string[]) => void;
  restore: (ids: readonly string[]) => void;
  close: () => void;
  saved?: () => void;
}

export function useHideToggle({ shown, drop, restore, close, saved }: HideToggleOptions) {
  const { api, toasts } = useRouter().options.context;

  return (id: string, hidden: boolean, message: ParseKeys) => {
    if (shown === 1) close();
    hideWithUndo(
      {
        toasts,
        send: (value) => api.assets.interact(id, { hidden: value }).then(saved),
        drop: () => {
          drop([id]);
        },
        restore: () => {
          restore([id]);
        },
      },
      hidden,
      message,
    );
  };
}
