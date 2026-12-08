import type { ParseKeys } from 'i18next';
import { z } from 'zod/mini';
import type { ValidationCode } from '../../api/problem';
import type { StorageConfig, StorageConfigs } from '../../api/storage-configs';
import { actionFailure, type Messages } from '../../shared/messages';

const stoppingPollMs = 2000;

export function storageSearch(search: Record<string, unknown>): { user?: string } {
  return { user: typeof search.user === 'string' ? search.user : undefined };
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
export type Asked = Exclude<Action, 'enable'>;

function actionOf(action: Action) {
  return { action, variant: action === 'remove' ? ('danger' as const) : ('secondary' as const) };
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
    actions: config.isStopping ? [] : [toggle, 'remove' as const].map(actionOf),
  };
}

export type StorageRow = ReturnType<typeof rowOf>;

export function asks(action: Action): action is Asked {
  return action !== 'enable';
}

export function confirmationOf(asked: Asked, config: StorageConfig) {
  const key = `storage.confirm.${asked}` as const;
  return {
    title: `${key}.title` as const,
    body: `${key}.body` as const,
    action: `${key}.action` as const,
    values: { path: config.rootPath, owner: config.ownerName, count: config.assetCount },
  };
}

export function run(configs: StorageConfigs, action: Action, id: string) {
  return configs[action](id);
}

function actionMessages(): Messages {
  return new Map([['storage_config_stopping', 'storage.errors.stopping']]);
}

export function actFailure(
  error: Error | null,
  answer: StorageConfig | true | null | undefined,
): ParseKeys | undefined {
  if (error) return actionFailure(error, actionMessages(), 'errors.generic');
  return answer === null ? 'storage.errors.gone' : undefined;
}

export function pollWhileStopping(query: { state: { data?: StorageConfig[] | null } }) {
  return query.state.data?.some((config) => config.isStopping) ? stoppingPollMs : false;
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
