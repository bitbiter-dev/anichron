import { notifyManager } from '@tanstack/react-query';
import { cleanup } from '@testing-library/react';
import { afterAll, afterEach, aroundEach, beforeAll, beforeEach, expect, vi } from 'vitest';
import '@testing-library/jest-dom/vitest';
import * as matchers from 'vitest-axe/matchers';
import { inAct } from './act';
import { installAnimations } from './animations';
import { stopApps } from './apps';
import { forgetNoticeLoop } from './notices';
import { forgetProxyAsks } from './handlers/proxies';
import { addThemeColourTags, removeThemeColourTags } from './index-head';
import { installIntersections, resetIntersections } from './intersections';
import { settleMotionFrames } from './motion';
import { forgetSources } from './object-urls';
import { forgetPictures } from './pictures';
import { forgetQueryClients, settleRequests } from './query-clients';
import { server } from './server';
import { asTest, forgetUnhandled } from './unhandled';

expect.extend(matchers);

// Testing Library advances fake timers only when it finds a `jest` global.
Object.assign(globalThis, { jest: { advanceTimersByTime: vi.advanceTimersByTime.bind(vi) } });

// Testing Library turns the act environment on only when it finds a `beforeAll` global.
Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true });

// A query's result reaches React on a timer, outside the act() of the test that awaited it.
notifyManager.setNotifyFunction(inAct);

beforeAll(() => {
  server.listen({ onUnhandledFrame: 'error' });
});

aroundEach((runTest, { task }) => asTest(task.fullTestName, runTest));

beforeEach(() => {
  vi.useFakeTimers();
  addThemeColourTags();
});

afterEach(async () => {
  let loop: Error | undefined;
  let unhandled: Error | undefined;
  try {
    try {
      await settleRequests();
    } finally {
      cleanup();
      stopApps();
    }
    await settleRequests();
  } finally {
    forgetQueryClients();
    forgetPictures();
    forgetSources();
    forgetProxyAsks();
    loop = forgetNoticeLoop();
    resetIntersections();
    document.documentElement.removeAttribute('lang');
    document.documentElement.removeAttribute('data-theme');
    document.documentElement.removeAttribute('style');
    removeThemeColourTags();
    localStorage.clear();
    server.resetHandlers();
    try {
      settleMotionFrames();
    } finally {
      vi.useRealTimers();
      await new Promise((resolve) => setTimeout(resolve, 0));
      Reflect.deleteProperty(document, 'visibilityState');
      Reflect.deleteProperty(document.documentElement, 'scrollHeight');
      Object.defineProperty(window, 'scrollY', { value: 0, configurable: true });
      unhandled = forgetUnhandled();
    }
  }
  const failures = [loop, unhandled].filter((failure) => failure !== undefined);
  if (failures.length > 0) throw new Error(failures.map((failure) => failure.message).join('\n\n'));
});

afterAll(() => {
  server.close();
});

// jsdom decodes no images; a test fires `load` or `error` on the <img> itself.
Object.defineProperty(HTMLImageElement.prototype, 'decode', {
  value: () => Promise.resolve(),
  configurable: true,
  writable: true,
});

// jsdom runs no Web Animations; faked on HTMLElement, out of Motion's sight.
installAnimations();

// jsdom lays nothing out; a test brings a watched element into view.
installIntersections();

// jsdom has no scrolling; the router restores the scroll position on every navigation.
Object.defineProperty(window, 'scrollTo', { value: () => undefined });

// jsdom plays no media; a test fires `playing`, `ended` or `error` on the <video> itself.
for (const method of ['play', 'pause', 'load'] as const)
  Object.defineProperty(HTMLMediaElement.prototype, method, {
    value: method === 'play' ? () => Promise.resolve() : () => undefined,
    configurable: true,
    writable: true,
  });

// jsdom makes no object URLs; a test replaces them to see which it makes and frees.
for (const method of ['createObjectURL', 'revokeObjectURL'] as const)
  Object.defineProperty(URL, method, {
    value: method === 'createObjectURL' ? () => 'blob:video' : () => undefined,
    configurable: true,
    writable: true,
  });

// jsdom matches no media query; a test replaces `matchMedia` to match one.
Object.defineProperty(window, 'matchMedia', {
  value: (media: string): Partial<MediaQueryList> => ({
    matches: false,
    media,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
  }),
  configurable: true,
  writable: true,
});
