import type { ParseKeys } from 'i18next';
import { useRouter } from '@tanstack/react-router';
import { mostInteractedAssets } from '../api/generated/limits';
import { sendInChunks } from './chunks';
import { actionFailure } from './messages';

export interface HiddenSeveralMessages {
  done: ParseKeys;
  failed: ParseKeys;
}

export interface HiddenSeveralEvents {
  drop: (ids: readonly string[]) => void;
  restore: (ids: readonly string[]) => void;
  applied?: () => void;
  done: () => void;
}

export function failureMessage(sent: number, error: unknown, failed: ParseKeys): ParseKeys {
  if (sent > 0) return failed;
  return actionFailure(error, failed);
}

export function useHiddenSeveral(
  hidden: boolean,
  messages: HiddenSeveralMessages,
  on: HiddenSeveralEvents,
) {
  const { api, toasts } = useRouter().options.context;

  const send = (ids: readonly string[], to: boolean) =>
    sendInChunks(
      ids,
      mostInteractedAssets,
      (chunk) => api.hidden.setHidden(chunk, to),
      () => on.applied?.(),
    );

  async function undo(ids: readonly string[]) {
    on.restore(ids);
    const { applied, unsent } = await send(ids, !hidden);
    on.drop(ids.filter((id) => !applied.has(id)));
    if (unsent.length > 0) toasts.show({ message: 'story.notSaved' });
  }

  return async (ids: readonly string[]) => {
    on.drop(ids);
    const { sent, applied, unsent, error } = await send(ids, hidden);
    on.restore(unsent);
    const changed = sent.filter((id) => applied.has(id));
    if (changed.length > 0)
      toasts.show({
        message: messages.done,
        values: { count: changed.length },
        action: { label: 'story.undo', onAction: () => void undo(changed) },
      });
    if (unsent.length > 0)
      toasts.show({
        message: failureMessage(sent.length, error, messages.failed),
        values: { count: unsent.length },
      });
    else on.done();
  };
}
