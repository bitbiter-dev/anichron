export function shareOf(part: number, whole: number) {
  return part / Math.max(1, whole);
}

export function widthOf(share: number) {
  return `${String(share * 100)}%`;
}

export function countOf(configs: readonly { assetCount: number }[]) {
  return configs.reduce((sum, config) => sum + config.assetCount, 0);
}

export function unservedOf(config: { served: boolean; isDisabled: boolean }) {
  return !config.served && !config.isDisabled;
}
