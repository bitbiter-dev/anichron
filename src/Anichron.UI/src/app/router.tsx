import {
  createBrowserHistory,
  createRootRouteWithContext,
  createRoute,
  createRouter,
  lazyRouteComponent,
  notFound,
  redirect,
  retainSearchParams,
  type RouterHistory,
} from '@tanstack/react-router';
import type { QueryClient } from '@tanstack/react-query';
import type { i18n, ParseKeys } from 'i18next';
import type { ApiClient } from '../api/client';
import type { Tabs } from '../api/tabs';
import { groups } from '../api/admin/work-items';
import {
  dayKey,
  dropFrames,
  hasPhotos,
  homeSearch,
  isCalendarDate,
  loadStory,
  recentDaysKey,
  storySearch,
} from '../features/on-this-day/day';
import { OnThisDayPage } from '../features/on-this-day/OnThisDayPage';
import { createTransitions, type Transitions } from '../features/on-this-day/transitions';
import { hiddenKey } from '../features/hidden/hidden';
import { removedKey } from '../features/removed/removed';
import { libraryKey } from '../features/settings/library';
import { undatedKey } from '../features/undated/undated';
import { countsQuery, listQuery } from '../features/admin/work-queue/cache';
import { linkedItem } from '../features/admin/work-queue/open';
import { workItemsKey, workItemsSearch } from '../features/admin/work-queue/route';
import {
  createLanguageChoice,
  type LanguageChoice,
  type LanguageSources,
} from '../shared/language';
import { createGlassChoice, type GlassChoice } from '../shared/glass';
import { selectionSearch } from '../shared/selection-entry';
import { createSettings, type Settings } from '../shared/settings';
import { createThemeChoice, type ThemeChoice } from '../shared/theme';
import { createToasts, type Toasts } from '../shared/toasts';
import { BusyPage } from '../shared/ui/CentredPage';
import { createBack, type Back } from './back';
import type { Install } from './install';
import { NotFound } from './NotFound';
import type { Updates } from './register-service-worker';
import { returnPath } from './return-path';
import { enterUnselected, turnsSelection } from './selection-route';
import { Shell } from './Shell';
import { SignedIn } from './SignedIn';
import { StartFailed } from './StartFailed';

interface AppSources extends LanguageSources {
  tabs: Tabs;
}

interface RouterContext {
  api: ApiClient;
  queryClient: QueryClient;
  back: Back;
  transitions: Transitions;
  theme: ThemeChoice;
  language: LanguageChoice;
  glass: GlassChoice;
  settings: Settings;
  i18n: i18n;
  updates: Updates;
  install: Install;
  toasts: Toasts;
}

function routeTree() {
  const rootRoute = createRootRouteWithContext<RouterContext>()({
    beforeLoad: ({ context }) => context.api.session.restore(),
    pendingComponent: BusyPage,
    pendingMs: 0,
    pendingMinMs: 0,
    errorComponent: StartFailed,
    notFoundComponent: NotFound,
  });

  const signedInRoute = createRoute({
    getParentRoute: () => rootRoute,
    id: 'signed-in',
    component: SignedIn,
    beforeLoad: ({ context, location }) => {
      const user = context.api.session.user();
      if (!user)
        throw redirect({
          href: context.api.session.signedOut()
            ? '/login'
            : `/login?redirect=${encodeURIComponent(location.href)}`,
        });
      return { user };
    },
  });

  const shellRoute = createRoute({
    getParentRoute: () => signedInRoute,
    id: 'shell',
    beforeLoad: ({ context, location }) => {
      if (context.user.mustChangePassword)
        throw redirect({ href: `/change-password?redirect=${encodeURIComponent(location.href)}` });
    },
    component: Shell,
  });

  const onThisDayRoute = createRoute({
    getParentRoute: () => shellRoute,
    id: 'on-this-day',
    validateSearch: homeSearch,
    search: { middlewares: [retainSearchParams(['earlier'])] },
    component: OnThisDayPage,
  });

  const homeRoute = createRoute({
    getParentRoute: () => onThisDayRoute,
    path: '/',
  });

  const storyRoute = createRoute({
    getParentRoute: () => onThisDayRoute,
    path: '/day/$date',
    validateSearch: storySearch,
    beforeLoad: ({ context, params, search, cause }) => {
      if (!hasPhotos(context.user)) throw redirect({ href: '/' });
      if (!isCalendarDate(params.date)) throw notFound();
      if (cause === 'enter') dropFrames(search);
    },
    loader: ({ cause, context, params, location }) =>
      cause === 'enter'
        ? loadStory(
            context.api,
            context.queryClient,
            params.date,
            storySearch(location.search).year,
          )
        : undefined,
    gcTime: 0,
    onLeave: ({ context, params }) => {
      void context.queryClient.invalidateQueries({ queryKey: dayKey(params.date) });
      void context.queryClient.invalidateQueries({ queryKey: recentDaysKey() });
    },
    component: lazyRouteComponent(() => import('../features/on-this-day/StoryPage'), 'StoryPage'),
    staticData: { area: '/' },
  });

  const settingsRoute = createRoute({
    getParentRoute: () => shellRoute,
    path: '/settings',
    onLeave: ({ context }) => {
      context.queryClient.removeQueries({ queryKey: libraryKey() });
    },
    component: lazyRouteComponent(
      () => import('../features/settings/SettingsPage'),
      'SettingsPage',
    ),
    staticData: { slot: 'account' },
  });

  const hiddenRoute = createRoute({
    getParentRoute: () => shellRoute,
    path: '/hidden',
    validateSearch: selectionSearch,
    beforeLoad: enterUnselected,
    onLeave: ({ context }) => {
      context.queryClient.removeQueries({ queryKey: hiddenKey() });
    },
    component: lazyRouteComponent(() => import('../features/hidden/HiddenPage'), 'HiddenPage'),
    staticData: { screen: { parent: '/settings' } },
  });

  const removedRoute = createRoute({
    getParentRoute: () => shellRoute,
    path: '/removed',
    validateSearch: selectionSearch,
    beforeLoad: enterUnselected,
    onLeave: ({ context }) => {
      context.queryClient.removeQueries({ queryKey: removedKey() });
    },
    component: lazyRouteComponent(() => import('../features/removed/RemovedPage'), 'RemovedPage'),
    staticData: { screen: { parent: '/settings' } },
  });

  const undatedRoute = createRoute({
    getParentRoute: () => shellRoute,
    path: '/undated',
    onLeave: ({ context }) => {
      context.queryClient.removeQueries({ queryKey: undatedKey() });
    },
    component: lazyRouteComponent(() => import('../features/undated/UndatedPage'), 'UndatedPage'),
    staticData: { screen: { parent: '/settings' } },
  });

  const passwordRoute = createRoute({
    getParentRoute: () => shellRoute,
    path: '/settings/password',
    component: lazyRouteComponent(
      () => import('../features/password/ChangePasswordPage'),
      'ChangePasswordPage',
    ),
    staticData: { screen: { title: 'password.title', parent: '/settings' } },
  });

  const animationsRoute = createRoute({
    getParentRoute: () => shellRoute,
    path: '/settings/animations',
    component: lazyRouteComponent(
      () => import('../features/settings/AnimationsPage'),
      'AnimationsPage',
    ),
    staticData: { screen: { title: 'settings.animations.title', parent: '/settings' } },
  });

  const forcedPasswordRoute = createRoute({
    getParentRoute: () => signedInRoute,
    path: '/change-password',
    beforeLoad: ({ context, search }) => {
      if (!context.user.mustChangePassword) throw redirect({ href: returnPath(search) });
    },
    component: lazyRouteComponent(
      () => import('../features/password/ChangePasswordPage'),
      'ForcedPasswordPage',
    ),
  });

  const adminRoute = createRoute({
    getParentRoute: () => shellRoute,
    id: 'admin',
    beforeLoad: ({ context }) => {
      if (!context.user.isAdmin) throw notFound();
      return { api: context.api.admin };
    },
  });

  const adminHomeRoute = createRoute({
    getParentRoute: () => adminRoute,
    path: '/admin',
    component: lazyRouteComponent(() => import('../features/admin/hub/AdminPage'), 'AdminPage'),
  });

  const newUserRoute = createRoute({
    getParentRoute: () => adminRoute,
    path: '/admin/users/new',
    component: lazyRouteComponent(
      () => import('../features/admin/user/NewUserPage'),
      'NewUserPage',
    ),
    staticData: { screen: { parent: '/admin' } },
  });

  const userRoute = createRoute({
    getParentRoute: () => adminRoute,
    path: '/admin/users/$id',
    component: lazyRouteComponent(() => import('../features/admin/user/UserPage'), 'UserPage'),
    staticData: { screen: { parent: '/admin' } },
  });

  const workItemsRoute = createRoute({
    getParentRoute: () => adminRoute,
    path: '/admin/work-items',
    validateSearch: workItemsSearch,
    loaderDeps: ({ search }) => search,
    loader: ({ context: { api, queryClient }, deps }) => {
      for (const group of groups())
        queryClient.infiniteQuery(listQuery(api, group)).catch(() => undefined);
      queryClient.query(countsQuery(api)).catch(() => undefined);
      return deps.item ? linkedItem(api, queryClient, deps.item) : null;
    },
    onLeave: ({ context }) => {
      context.queryClient.removeQueries({ queryKey: workItemsKey() });
    },
    component: lazyRouteComponent(
      () => import('../features/admin/work-queue/WorkItemsPage'),
      'WorkItemsPage',
    ),
    staticData: { screen: { parent: '/admin' } },
  });

  const loginRoute = createRoute({
    getParentRoute: () => rootRoute,
    path: '/login',
    beforeLoad: ({ context, search }) => {
      if (context.api.session.isSignedIn()) throw redirect({ href: returnPath(search) });
    },
    component: lazyRouteComponent(() => import('../features/login/LoginPage'), 'LoginPage'),
  });

  return rootRoute.addChildren([
    signedInRoute.addChildren([
      shellRoute.addChildren([
        onThisDayRoute.addChildren([homeRoute, storyRoute]),
        settingsRoute,
        hiddenRoute,
        removedRoute,
        undatedRoute,
        passwordRoute,
        animationsRoute,
        adminRoute.addChildren([adminHomeRoute, newUserRoute, userRoute, workItemsRoute]),
      ]),
      forcedPasswordRoute,
    ]),
    loginRoute,
  ]);
}

export function createAppRouter(
  api: ApiClient,
  queryClient: QueryClient,
  updates: Updates,
  install: Install,
  sources: AppSources,
  makeHistory: () => RouterHistory = createBrowserHistory,
) {
  const history = makeHistory();
  const toasts = createToasts();
  const settings = createSettings(api, sources.tabs, toasts);
  let scrolls = true;
  const router = createRouter({
    routeTree: routeTree(),
    history,
    scrollRestoration: () => scrolls,
    defaultNotFoundComponent: NotFound,
    context: {
      api,
      queryClient,
      back: createBack(history),
      transitions: createTransitions(history, api.media.downloads),
      theme: createThemeChoice(),
      language: createLanguageChoice(api, settings, sources),
      glass: createGlassChoice(api, settings),
      settings,
      i18n: sources.i18n,
      updates,
      install,
      toasts,
    },
  });
  router.subscribe('onBeforeLoad', (move) => {
    scrolls = !turnsSelection(move);
  });
  api.session.onUserChange(() => {
    queryClient.clear();
    toasts.clear();
  });
  api.session.onChange(() => {
    void router.invalidate();
  });
  return router;
}

declare module '@tanstack/react-router' {
  interface Register {
    router: ReturnType<typeof createAppRouter>;
  }
  interface HistoryState {
    overScreen?: true;
  }
  interface StaticDataRouteOption {
    screen?: { title?: ParseKeys; parent?: string };
    area?: string;
    slot?: 'account';
  }
}
