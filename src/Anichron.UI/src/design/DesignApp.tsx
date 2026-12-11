import {
  createMemoryHistory,
  createRootRouteWithContext,
  createRouter,
  RouterProvider,
} from '@tanstack/react-router';
import { useState } from 'react';
import { I18nextProvider } from 'react-i18next';
import type { RouterContext } from '../app/router';
import { createI18n } from '../i18n/i18n';
import { loaders } from '../i18n/languages';
import { DesignPage } from './DesignPage';

const neverRenewed = () => () => Promise.resolve(false);

function designRouter(tokens: string) {
  const rootRoute = createRootRouteWithContext<RouterContext>()({
    component: () => <DesignPage tokens={tokens} />,
  });
  return createRouter({
    routeTree: rootRoute,
    history: createMemoryHistory(),
    context: { api: { media: { renewOnce: neverRenewed } } } as unknown as RouterContext,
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
