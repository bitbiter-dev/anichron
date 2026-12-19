export function inSection<T>(entries: Record<string, T>, section: string) {
  const prefix = `${section} / `;
  return Object.entries(entries)
    .filter(([key]) => key.startsWith(prefix))
    .map(([key, entry]) => ({ name: key.slice(prefix.length), entry }));
}
