import { useMatches, useRouter, type AnyRoute } from '@tanstack/react-router';

export function useLitTab(tabs: readonly string[]) {
  const routes: Partial<Record<string, AnyRoute>> = useRouter().routesByPath;
  const path = useMatches({ select: (matches) => matches.map((match) => match.fullPath).at(-1) });
  for (
    let at: string | undefined = path;
    at !== undefined;
    at = routes[at]?.options.staticData?.screen?.parent
  )
    if (tabs.includes(at)) return at;
  return undefined;
}
