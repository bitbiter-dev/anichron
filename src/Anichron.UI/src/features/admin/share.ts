export function shareOf(part: number, whole: number) {
  return whole === 0 ? 0 : part / whole;
}

export function countOf(configs: readonly { assetCount: number }[]) {
  return configs.reduce((sum, config) => sum + config.assetCount, 0);
}

export function unservedOf(config: { served: boolean; isDisabled: boolean }) {
  return !config.served && !config.isDisabled;
}
