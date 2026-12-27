import { useRouter } from '@tanstack/react-router';
import { hideWithUndo } from '../../shared/hide-flow';

interface UnhideOptions {
  shown: number;
  drop: (ids: readonly string[]) => void;
  restore: (ids: readonly string[]) => void;
  close: () => void;
  saved: () => void;
}

export function useUnhide({ shown, drop, restore, close, saved }: UnhideOptions) {
  const { api, toasts } = useRouter().options.context;

  return (id: string) => {
    if (shown === 1) close();
    hideWithUndo(
      {
        toasts,
        send: (hidden) => api.assets.interact(id, { hidden }).then(saved),
        drop: () => {
          drop([id]);
        },
        restore: () => {
          restore([id]);
        },
      },
      false,
      'hidden.unhidden',
    );
  };
}
