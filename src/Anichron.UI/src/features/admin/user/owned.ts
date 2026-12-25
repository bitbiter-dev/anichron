import type { StorageConfig } from '../../../api/admin/storage-configs';
import { countOf, shareOf } from '../share';

function segmentsOf(path: string) {
  return path.split('/').filter((segment) => segment !== '');
}

function sharedLength(first: readonly string[], rest: readonly string[][]) {
  const length = first.findIndex((segment, index) => rest.some((path) => path[index] !== segment));
  return length === -1 ? first.length : length;
}

function pathOf(segments: readonly string[]) {
  return `/${segments.join('/')}`;
}

export function foldersOf(configs: readonly StorageConfig[]) {
  const owned = configs.map((config) => ({ config, segments: segmentsOf(config.rootPath) }));
  const [first, ...rest] = owned;
  if (!first) return { root: undefined, folders: [] };
  const shared = sharedLength(
    first.segments,
    rest.map(({ segments }) => segments),
  );
  return {
    root: pathOf(first.segments.slice(0, shared)),
    folders: owned.map(({ config, segments }) => ({
      config,
      path: pathOf(segments.slice(shared)),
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
