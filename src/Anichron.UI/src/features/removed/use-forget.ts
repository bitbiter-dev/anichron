import { useRouter } from '@tanstack/react-router';
import { mostPurgedAssets } from '../../api/generated/limits';
import { sendInChunks } from '../../shared/chunks';
import { useConfirmation } from '../../shared/use-confirmation';
import { toastsOf } from './forget';

interface ForgetEvents {
  sent: (ids: readonly string[]) => void;
  refused: () => void;
  done: () => void;
}

export function useForget(on: ForgetEvents, closesWith: boolean) {
  const { api, toasts } = useRouter().options.context;

  async function forget(ids: readonly string[]) {
    const outcome = await sendInChunks(
      ids,
      mostPurgedAssets,
      (chunk) => api.softDeleted.purge(chunk),
      on.sent,
    );
    for (const toast of toastsOf(outcome)) toasts.show(toast);
    if (outcome.sent.some((id) => !outcome.applied.has(id))) on.refused();
    if (outcome.unsent.length === 0) on.done();
  }

  const { ask, confirmation } = useConfirmation(
    (ids: readonly string[]) => ({
      prefix: 'removed.confirm',
      alert: true,
      values: { count: ids.length },
    }),
    (ids) => void forget(ids),
    closesWith,
  );
  return {
    ask: (ids: readonly string[]) => () => {
      ask(ids);
    },
    confirmation,
  };
}
