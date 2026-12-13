import {
  createMemoryHistory,
  createRootRouteWithContext,
  createRouter,
  RouterProvider,
  type RegisteredRouter,
} from '@tanstack/react-router';
import { useState } from 'react';
import { I18nextProvider } from 'react-i18next';
import { createI18n } from '../i18n/i18n';
import { loaders } from '../i18n/languages';
import { DesignPage } from './DesignPage';

type RouterContext = RegisteredRouter['options']['context'];

const neverRenews = () => () => Promise.resolve(false);
const nothing = () => undefined;
const noSource = () => null;

function noDownloads() {
  const downloaded = { sourceOf: noSource, picturesSettled: true };
  return {
    claim: () => ({ keep: nothing, withdraw: nothing }),
    picture: () => Promise.resolve(false),
    sourceOf: noSource,
    failed: () => false,
    retry: nothing,
    snapshot: () => downloaded,
    subscribe: () => nothing,
  };
}

function designRouter(tokens: string) {
  const rootRoute = createRootRouteWithContext<RouterContext>()({
    component: () => <DesignPage tokens={tokens} />,
  });
  return createRouter({
    routeTree: rootRoute,
    history: createMemoryHistory(),
    context: {
      api: { media: { renewOnce: neverRenews, downloads: noDownloads() } },
    } as unknown as RouterContext,
  });
}

export function DesignApp({ tokens }: { tokens: string }) {
  const [router] = useState(() => designRouter(tokens));
  const [i18n] = useState(() => createI18n('en-US', 'en', loaders()));
  return (
    <I18nextProvider i18n={i18n}>
      <RouterProvider router={router} />
    </I18nextProvider>
  );
}
