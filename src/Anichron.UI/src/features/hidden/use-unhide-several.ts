import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { mostInteractedAssets } from '../../api/generated/limits';
import { sendInChunks } from '../../shared/chunks';

interface UnhideEvents {
  drop: (ids: readonly string[]) => void;
  restore: (ids: readonly string[]) => void;
  applied: () => void;
  done: () => void;
}

export function useUnhideSeveral(on: UnhideEvents) {
  const { api, toasts } = useRouter().options.context;
  const [asked, setAsked] = useState<readonly string[] | null>(null);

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
    const { sent, applied, unsent } = await send(ids, false);
    on.restore(unsent);
    const unhidden = sent.filter((id) => applied.has(id));
    if (unhidden.length > 0)
      toasts.show({
        message: 'hidden.unhiddenCount',
        values: { count: unhidden.length },
        action: { label: 'story.undo', onAction: () => void hideAgain(unhidden) },
      });
    if (unsent.length > 0)
      toasts.show({ message: 'hidden.unhideFailed', values: { count: unsent.length } });
    else on.done();
  }

  return {
    asked: asked?.length ?? 0,
    ask: (ids: readonly string[]) => () => {
      setAsked(ids);
    },
    cancel: () => {
      setAsked(null);
    },
    confirm: () => {
      setAsked(null);
      void unhide(asked as readonly string[]);
    },
  };
}
