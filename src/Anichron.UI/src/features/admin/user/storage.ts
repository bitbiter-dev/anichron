import type { ParseKeys } from 'i18next';
import { z } from 'zod/mini';
import type { ValidationCode } from '../../../api/problem';
import type { StorageConfig, StorageConfigs } from '../../../api/admin/storage-configs';
import { actionFailure, type Messages } from '../../../shared/messages';
import type { Asking } from '../../../shared/use-confirmation';
import { unservedOf } from '../share';

const stoppingPollMs = 2000;

export type Action = 'disable' | 'enable' | 'remove';

type Outcome = StorageConfig | true | null;

export type Prompt = Pick<Asking, 'prefix' | 'alert'>;

interface StorageAction {
  prompt?: Prompt;
  tone: 'neutral' | 'danger';
  send: (configs: StorageConfigs, id: string) => Promise<Outcome>;
}

export function actionOf(action: Action): StorageAction {
  const actions: Record<Action, StorageAction> = {
    disable: {
      prompt: { prefix: 'storage.confirm.disable', alert: true },
      tone: 'neutral',
      send: (configs, id) => configs.disable(id),
    },
    enable: {
      tone: 'neutral',
      send: (configs, id) => configs.enable(id),
    },
    remove: {
      prompt: { prefix: 'storage.confirm.remove', alert: true },
      tone: 'danger',
      send: (configs, id) => configs.remove(id),
    },
  };
  return actions[action];
}

function markOf(config: StorageConfig): 'unserved' | 'disabled' | undefined {
  if (unservedOf(config)) return 'unserved';
  return config.isDisabled && !config.isStopping ? 'disabled' : undefined;
}

export function rowOf(config: StorageConfig) {
  const toggle: Action = config.isDisabled ? 'enable' : 'disable';
  return {
    config,
    mark: markOf(config),
    stopping: config.isStopping,
    stoppingItem: config.stoppingItemId ?? undefined,
    actions: config.isStopping ? [] : [toggle, 'remove' as const],
  };
}

export type StorageRow = ReturnType<typeof rowOf>;

export function askingOf(prompt: Prompt, config: StorageConfig): Asking {
  return {
    ...prompt,
    values: { path: config.rootPath, owner: config.ownerName, count: config.assetCount },
  };
}

function actionMessages(): Messages {
  return new Map([['storage_config_stopping', 'storage.errors.stopping']]);
}

export function actFailure(
  error: Error | null,
  answer: Outcome | undefined,
): ParseKeys | undefined {
  if (error) return actionFailure(error, 'errors.generic', actionMessages());
  return answer === null ? 'storage.errors.gone' : undefined;
}

export function pollWhileStopping(query: { state: { data?: StorageConfig[] | null } }) {
  return query.state.data?.some((config) => config.isStopping) ? stoppingPollMs : undefined;
}

export function addSchema() {
  const required = z.minLength(1, { error: 'required' satisfies ValidationCode });
  return z.object({
    userId: z.string(),
    rootPath: z.string().check(required),
  });
}

export function addMessages(): Messages {
  return new Map([
    ['path_invalid', 'storage.add.errors.pathInvalid'],
    ['path_already_assigned', 'storage.add.errors.pathAlreadyAssigned'],
    ['path_overlaps', 'storage.add.errors.pathOverlaps'],
  ]);
}
