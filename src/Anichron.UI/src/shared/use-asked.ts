import { useDialog } from './use-dialog';

export function useAsked(act: (ids: readonly string[]) => Promise<void>, during: boolean) {
  const dialog = useDialog<readonly string[]>(during);
  return {
    isOpen: dialog.isOpen,
    asked: dialog.shown?.length ?? 0,
    ask: (ids: readonly string[]) => () => {
      dialog.open(ids);
    },
    cancel: dialog.close,
    confirm: () => {
      dialog.close();
      void act(dialog.shown as readonly string[]);
    },
  };
}
