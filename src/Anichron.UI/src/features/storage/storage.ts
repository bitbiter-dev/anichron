import type { ParseKeys } from 'i18next';
import { z } from 'zod/mini';
import { problemOf, type ValidationCode } from '../../api/problem';
import type { StorageConfig, StorageConfigs } from '../../api/storage-configs';
import { messageKey, type Messages } from '../../shared/messages';
import type { Asking } from '../../shared/use-confirmation';

const stoppingPollMs = 2000;

// Stryker disable next-line BlockStatement
export function storageSearch(search: Record<string, unknown>): { user?: string } {
  // Stryker disable next-line ObjectLiteral
  return { user: search.user as string | undefined };
}

export interface OwnerGroup {
  ownerId: string;
  ownerName: string;
  configs: StorageConfig[];
}

export function groupsOf(configs: readonly StorageConfig[]): OwnerGroup[] {
  const groups = new Map<string, OwnerGroup>();
  for (const config of configs) {
    const group = groups.get(config.ownerId) ?? {
      ownerId: config.ownerId,
      ownerName: config.ownerName,
      configs: [],
    };
    group.configs.push(config);
    groups.set(config.ownerId, group);
  }
  return [...groups.values()];
}

export type Action = 'disable' | 'enable' | 'remove';

type Outcome = StorageConfig | true | null;

export type Prompt = Pick<Asking, 'prefix' | 'alert'>;

interface StorageAction {
  prompt?: Prompt;
  variant: 'secondary' | 'danger';
  send: (configs: StorageConfigs, id: string) => Promise<Outcome>;
}

export function actionOf(action: Action): StorageAction {
  const actions: Record<Action, StorageAction> = {
    disable: {
      prompt: { prefix: 'storage.confirm.disable', alert: true },
      variant: 'secondary',
      send: (configs, id) => configs.disable(id),
    },
    enable: {
      variant: 'secondary',
      send: (configs, id) => configs.enable(id),
    },
    remove: {
      prompt: { prefix: 'storage.confirm.remove', alert: true },
      variant: 'danger',
      send: (configs, id) => configs.remove(id),
    },
  };
  return actions[action];
}

export function rowOf(config: StorageConfig) {
  const marks = [
    [config.isDisabled && !config.isStopping, 'storage.disabled'],
    [!config.served && !config.isDisabled, 'storage.unserved'],
  ] as const;
  const toggle: Action = config.isDisabled ? 'enable' : 'disable';
  return {
    config,
    marks: marks.filter(([shown]) => shown).map(([, label]) => label),
    stopping: config.isStopping,
    stoppingItem: config.stoppingItemId ?? undefined,
    actions: [toggle, 'remove' as const],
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
  if (error) return messageKey(problemOf(error).code, actionMessages());
  return answer === null ? 'storage.errors.gone' : undefined;
}

export function pollWhileStopping(query: { state: { data?: StorageConfig[] | null } }) {
  return query.state.data?.some((config) => config.isStopping) ? stoppingPollMs : undefined;
}

export function addSchema() {
  const required = z.minLength(1, { error: 'required' satisfies ValidationCode });
  return z.object({
    userId: z.string().check(required),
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
