import type { ParseKeys } from 'i18next';
import { useRouter } from '@tanstack/react-router';
import { mostInteractedAssets } from '../../api/generated/limits';
import { sendInChunks } from '../../shared/chunks';
import { actionFailure } from '../../shared/messages';
import { useAsked } from '../../shared/use-asked';

interface UnhideEvents {
  drop: (ids: readonly string[]) => void;
  restore: (ids: readonly string[]) => void;
  applied: () => void;
  done: () => void;
}

export function unhideFailureMessage(sent: number, error: unknown): ParseKeys {
  if (sent > 0) return 'hidden.unhideFailed';
  return actionFailure(error, new Map(), 'hidden.unhideFailed');
}

export function useUnhideSeveral(on: UnhideEvents) {
  const { api, toasts } = useRouter().options.context;

  const send = (ids: readonly string[], hidden: boolean) =>
    sendInChunks(
      ids,
      mostInteractedAssets,
      (chunk) => api.hidden.setHidden(chunk, hidden),
      on.applied,
    );

  async function hideAgain(ids: readonly string[]) {
    on.restore(ids);
    const { applied, unsent } = await send(ids, true);
    on.drop(ids.filter((id) => !applied.has(id)));
    if (unsent.length > 0) toasts.show({ message: 'story.notSaved' });
  }

  async function unhide(ids: readonly string[]) {
    on.drop(ids);
    const { sent, applied, unsent, error } = await send(ids, false);
    on.restore(unsent);
    const unhidden = sent.filter((id) => applied.has(id));
    if (unhidden.length > 0)
      toasts.show({
        message: 'hidden.unhiddenCount',
        values: { count: unhidden.length },
        action: { label: 'story.undo', onAction: () => void hideAgain(unhidden) },
      });
    if (unsent.length > 0)
      toasts.show({
        message: unhideFailureMessage(sent.length, error),
        values: { count: unsent.length },
      });
    else on.done();
  }

  return useAsked(unhide);
}
