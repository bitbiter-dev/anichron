import type { HistoryLocation, RouterHistory } from '@tanstack/react-router';

export type Back = ReturnType<typeof createBack>;

export function createBack(history: RouterHistory) {
  const paths = new Map<number, string>();
  let landing: Promise<void> | undefined;
  let land: (() => void) | undefined;
  const record = ({ pathname, state }: HistoryLocation) => paths.set(state.__TSR_index, pathname);
  record(history.location);
  history.subscribe(({ location }) => {
    landing = undefined;
    record(location);
    land?.();
  });

  function travel(steps: number) {
    const landed = new Promise<void>((resolve) => {
      land = resolve;
    });
    landing = landed;
    history.go(-steps);
    return landed;
  }

  return {
    leave: () => landing ?? travel(1),
    to: (href: string) => {
      if (landing) return;
      const [parent] = href.split('?');
      const { pathname, state } = history.location;
      const index = state.__TSR_index;
      let first = index;
      while (pathname !== parent && paths.get(first - 1) === pathname) first--;
      if (paths.get(first - 1) === parent) void travel(index - first + 1);
      else if (first < index)
        void travel(index - first).then(() => {
          history.replace(href);
        });
      else history.replace(href);
    },
  };
}
