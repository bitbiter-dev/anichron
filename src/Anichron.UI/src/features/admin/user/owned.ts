import type { StorageConfig } from '../../../api/storage-configs';
import { countOf, shareOf } from '../share';

function segmentsOf(path: string) {
  return path.split('/').filter((segment) => segment !== '');
}

function sharedLength(paths: readonly string[][]) {
  const [first = [], ...rest] = paths;
  const length = first.findIndex((segment, index) => rest.some((path) => path[index] !== segment));
  return length === -1 ? first.length : length;
}

function pathOf(segments: readonly string[]) {
  return `/${segments.join('/')}`;
}

export function foldersOf(configs: readonly StorageConfig[]) {
  const paths = configs.map((config) => segmentsOf(config.rootPath));
  const shared = sharedLength(paths);
  return {
    root: configs.length > 0 ? pathOf(paths[0]?.slice(0, shared) ?? []) : undefined,
    folders: configs.map((config, index) => ({
      config,
      path: pathOf(paths[index]?.slice(shared) ?? []),
    })),
  };
}

function shareLineOf(count: number, share: number) {
  if (count === 0) return undefined;
  const percent = Math.round(share * 100);
  return percent < 1
    ? ({ key: 'admin.user.shareUnder' } as const)
    : ({ key: 'admin.user.share', percent } as const);
}

export function holdingOf(owned: readonly StorageConfig[], all: readonly StorageConfig[]) {
  const count = countOf(owned);
  const share = shareOf(count, countOf(all));
  return { count, share, shareLine: shareLineOf(count, share) };
}

export function initialOf(name: string) {
  return name.slice(0, 1).toUpperCase();
}
