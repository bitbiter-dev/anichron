import type { ParseKeys } from 'i18next';
import { useRouter } from '@tanstack/react-router';
import { mostInteractedAssets } from '../../api/generated/limits';
import { sendInChunks } from '../../shared/chunks';
import { actionFailure } from '../../shared/messages';

interface UnhideSeveralEvents {
  drop: (ids: readonly string[]) => void;
  restore: (ids: readonly string[]) => void;
  applied: () => void;
  done: () => void;
}

export function failureMessage(sent: number, error: unknown, failed: ParseKeys): ParseKeys {
  if (sent > 0) return failed;
  return actionFailure(error, failed);
}

export function useUnhideSeveral(on: UnhideSeveralEvents) {
  const { api, toasts } = useRouter().options.context;

  const send = (ids: readonly string[], hidden: boolean) =>
    sendInChunks(
      ids,
      mostInteractedAssets,
      (chunk) => api.hidden.setHidden(chunk, hidden),
      on.applied,
    );

  async function undo(ids: readonly string[]) {
    on.restore(ids);
    const { sent, applied, unsent, error } = await send(ids, true);
    on.drop(ids.filter((id) => !applied.has(id)));
    if (unsent.length > 0)
      toasts.show({
        message: failureMessage(sent.length, error, 'story.notSavedCount'),
        values: { count: unsent.length },
      });
  }

  return async (ids: readonly string[]) => {
    on.drop(ids);
    const { sent, applied, unsent, error } = await send(ids, false);
    on.restore(unsent);
    const changed = sent.filter((id) => applied.has(id));
    if (changed.length > 0)
      toasts.show({
        message: 'hidden.unhiddenCount',
        values: { count: changed.length },
        action: { label: 'story.undo', onAction: () => void undo(changed) },
      });
    if (unsent.length > 0)
      toasts.show({
        message: failureMessage(sent.length, error, 'hidden.unhideFailed'),
        values: { count: unsent.length },
      });
    else on.done();
  };
}
