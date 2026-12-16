import type { ParseKeys, TFunction } from 'i18next';

export function listed(t: TFunction, parts: readonly string[]) {
  return t('admin.listed', { parts, formatParams: { parts: { type: 'unit', style: 'short' } } });
}

export function marksOf(t: TFunction, badges: readonly ParseKeys[]) {
  return listed(
    t,
    badges.map((badge) => t(badge)),
  );
}
