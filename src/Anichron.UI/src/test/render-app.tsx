import { createMemoryHistory, type RouterHistory } from '@tanstack/react-router';
import { render } from '@testing-library/react';
import { createApiClient } from '../api/client';
import type { Display } from '../api/display';
import type { Tabs } from '../api/tabs';
import { App } from '../app/App';
import { createQueryClient } from '../app/query-client';
import { createAppRouter } from '../app/router';
import { keepInstallPrompt } from '../app/install';
import { createI18n } from '../i18n/i18n';
import { resolveLanguage } from '../i18n/languages';
import { inAct } from './act';
import { startTestApp } from './apps';
import { fakeDisplay } from './display';
import { listenersAddedBy } from './listeners';
import { bundledTranslations } from './translations';
import { noticeGuard } from './notices';
import { memoryUrls } from './object-urls';
import { loadImage } from './pictures';
import { settled, track } from './query-clients';
import { sharedTabs } from './tabs';
import { fakeUpdates } from './updates';

import.meta.glob(['../features/**/*Page.tsx', '../api/event-stream.ts'], { eager: true });

export interface AppOptions {
  readonly tabs?: Tabs;
  readonly display?: Display;
  readonly dateLocale?: string;
  readonly browser?: readonly string[];
  readonly history?: RouterHistory;
}

function withDefaults({ tabs = sharedTabs().tab(), display = fakeDisplay() }: AppOptions) {
  return { tabs, display };
}

function localeOf({ dateLocale = 'en-US', browser = ['en-US'] }: AppOptions) {
  return { dateLocale, browser };
}

export function renderApp(path: string, options: AppOptions = {}) {
  const { tabs, display } = withDefaults(options);
  const { dateLocale, browser } = localeOf(options);
  const i18n = createI18n(dateLocale, resolveLanguage(null, browser), bundledTranslations());
  const history = options.history ?? createMemoryHistory({ initialEntries: [path] });
  const updates = fakeUpdates();
  const api = createApiClient(tabs, display, memoryUrls());
  const { downloads, renewOnce } = api.media;
  const guarded = noticeGuard();
  let keeping = false;
  const inside = (keep: () => void) => {
    keeping = true;
    try {
      keep();
    } finally {
      keeping = false;
    }
  };
  const { made: router, remove: removeListeners } = listenersAddedBy(() =>
    createAppRouter(
      {
        ...api,
        media: {
          loadImage: (url) => settled(loadImage(url)),
          downloads: {
            ...downloads,
            picture: (url) => settled(downloads.picture(url)),
            claim: (rank) => {
              const claim = downloads.claim(rank);
              return {
                keep: (wanted) => {
                  inside(() => {
                    claim.keep(wanted);
                  });
                },
                withdraw: () => {
                  inside(claim.withdraw);
                },
              };
            },
            subscribe: (listener) =>
              downloads.subscribe(() => {
                guarded(() => {
                  if (keeping) listener();
                  else inAct(listener);
                });
              }),
          },
          renewOnce: () => {
            const renewal = renewOnce();
            return (source) => settled(renewal(source));
          },
          unwatchLeaving: api.media.unwatchLeaving,
        },
      },
      track(createQueryClient()),
      updates,
      keepInstallPrompt(),
      { i18n, tabs, browser },
      () => history,
    ),
  );
  const stop = startTestApp(router.options.context, removeListeners);
  const rendered = render(<App router={router} i18n={i18n} />);
  const unmount = () => {
    rendered.unmount();
    stop();
  };
  return { ...rendered, unmount, router, i18n, updates };
}
