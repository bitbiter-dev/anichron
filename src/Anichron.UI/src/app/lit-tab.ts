import { useMatches, useRouter, type StaticDataRouteOption } from '@tanstack/react-router';

type Routes = Partial<Record<string, { options: { staticData?: StaticDataRouteOption } }>>;

export function litTab(path: string | undefined, tabs: readonly string[], routes: Routes) {
  for (let at = path; at !== undefined; at = routes[at]?.options.staticData?.screen?.parent)
    if (tabs.includes(at)) return at;
  return undefined;
}

export function useLitTab(tabs: readonly string[]) {
  const routes: Routes = useRouter().routesByPath;
  const path = useMatches({ select: (matches) => matches.map((match) => match.fullPath).at(-1) });
  return litTab(path, tabs, routes);
}
