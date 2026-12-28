import assert from 'node:assert/strict';
import { globSync, readFileSync } from 'node:fs';
import { matchesGlob } from 'node:path';
import { describe, test } from 'node:test';
import { ESLint } from 'eslint';
import tseslint from 'typescript-eslint';

const guardRules = new Set([
  'no-restricted-syntax',
  'no-restricted-globals',
  'no-restricted-properties',
  'no-restricted-imports',
  'jsx-a11y/no-autofocus',
  'compat/compat',
  'react/jsx-no-literals',
]);

const eslint = new ESLint({
  overrideConfig: [
    tseslint.configs.disableTypeChecked,
    { languageOptions: { parserOptions: { projectService: false } } },
  ],
  ruleFilter: ({ ruleId }) => guardRules.has(ruleId),
});

async function reports(filePath: string, code: string) {
  const [result] = await eslint.lintText(code, { filePath });
  return result?.messages ?? [];
}

async function messages(filePath: string, code: string) {
  return (await reports(filePath, code)).map(({ message }) => message);
}

const snippets = {
  routerContextMember: [
    'export function f(r: { options: { context: unknown } }) { return r.options.context; }',
    '(ADR 0033)',
  ],
  routerContextDestructured: [
    'export function f(o: { context: unknown }) { const { context } = o; return context; }',
    '(ADR 0033)',
  ],
  routerContextNested: [
    'export function f(r: { options: { context: { api: unknown } } }) { const { options: { context: { api } } } = r; return api; }',
    '(ADR 0033)',
  ],
  routerContextParameter: [
    'export function f({ context }: { context: unknown }) { return context; }',
    '(ADR 0033)',
  ],
  routeContextMember: [
    'export function f(r: { useRouteContext: () => unknown }) { return r.useRouteContext(); }',
    '(ADR 0033)',
  ],
  routeContextImport: [
    "import { useRouteContext } from '@tanstack/react-router';\nexport const f = useRouteContext;",
    '(ADR 0033)',
  ],
  adminContextHook: [
    "import { useAdminContext } from './use-admin-context';\nexport function f() { return useAdminContext().api.users; }",
    '(ADR 0033)',
  ],
  ownClient: [
    "import createClient from 'openapi-fetch';\nexport const f = createClient;",
    'the client it is handed',
  ],
  ownClientNamed: [
    "import { default as createClient } from 'openapi-fetch';\nexport const f = createClient;",
    'the client it is handed',
  ],
  ownPathClient: [
    "import { createPathBasedClient } from 'openapi-fetch';\nexport const f = createPathBasedClient;",
    'the client it is handed',
  ],
  everyPath: [
    "import type { Client } from 'openapi-fetch';\nimport type { components, paths } from '../generated/v1';\nexport type F = [Client<paths>, components];",
    'the client it is handed',
  ],
  everyPathNamespace: [
    "import type * as v1 from '../generated/v1';\nexport type F = v1.paths;",
    'the client it is handed',
  ],
  everyPathExtension: [
    "import type { paths } from '../generated/v1.js';\nexport type F = paths;",
    'the client it is handed',
  ],
  everyPathInline: ["export type F = import('../generated/v1').paths;", 'the client it is handed'],
  everyPathOfSession: [
    "import type { createSession } from '../session';\nexport type F = Parameters<typeof createSession>[0];",
    'the client it is handed',
  ],
  everyPathOfLoadedSession: [
    "export const f = async () => (await import('../session')).createSession;",
    'the client it is handed',
  ],
  everyPathOfTemplateSession: [
    'export const f = async () => (await import(`../session`)).createSession;',
    'the client it is handed',
  ],
  ownClientFile: [
    "import createClient from 'openapi-fetch/dist/index.mjs';\nexport const f = createClient;",
    'the client it is handed',
  ],
  ownClientPath: [
    "import createClient from '../../node_modules/openapi-fetch/dist/index.mjs';\nexport const f = createClient;",
    'the client it is handed',
  ],
  loadedClientFile: [
    "export const f = async () => (await import('openapi-fetch/dist/index.mjs')).default;",
    'the client it is handed',
  ],
  templateClientFile: [
    'export const f = async () => (await import(`openapi-fetch/dist/index.mjs`)).default;',
    'the client it is handed',
  ],
  castNever: [
    "import type { Client } from 'openapi-fetch';\nimport type { AdminPaths } from './paths';\nexport const f = (c: Client<AdminPaths>) => c.GET('/api/v1/assets' as never);",
    'the client it is handed',
  ],
  castUnknown: [
    "import type { Client } from 'openapi-fetch';\nimport type { AdminPaths } from './paths';\nexport const f = (c: unknown) => c as unknown as Client<AdminPaths>;",
    'the client it is handed',
  ],
  castLiteral: [
    "export function f() { const path = '/api/v1/assets' as '/api/v1/users'; return path; }",
    'the client it is handed',
  ],
  castTemplate: [
    "export function f() { const path = `/api/v1/assets` as '/api/v1/users'; return path; }",
    'the client it is handed',
  ],
  castArgument: [
    "import type { Client } from 'openapi-fetch';\nimport type { AdminPaths } from './paths';\nexport const f = (client: Client<AdminPaths>, path: string) => client.GET(path as '/api/v1/users');",
    'the client it is handed',
  ],
  castPath: [
    "export function f(media: string) { const path = media as '/api/v1/users'; return path; }",
    'the client it is handed',
  ],
  castPathAlias: [
    "type Users = '/api/v1/users';\nexport const f = (media: string) => media as Users;",
    'the client it is handed',
  ],
  castPathAngle: [
    "export const f = (media: string) => <'/api/v1/users'>media;",
    'the client it is handed',
  ],
  castPathKey: [
    "import type { AdminPaths } from './paths';\nexport const f = (media: string) => media as keyof AdminPaths;",
    'the client it is handed',
  ],
  castPathList: [
    "import type { AdminPaths } from './paths';\nexport const f = (media: string[]) => media as (keyof AdminPaths)[];",
    'the client it is handed',
  ],
  castData: [
    "import type { WorkItem, WorkItemGroup } from './work-items';\nexport function f(data: string) { return [JSON.parse(data) as WorkItem, Object.keys(data) as WorkItemGroup[], data as string, ['users'] as const, 'users' as const]; }",
    'the client it is handed',
  ],
  templateClient: [
    'export const f = async () => (await import(`openapi-fetch`)).default;',
    'the client it is handed',
  ],
  loadedClient: [
    "export const f = async () => (await import('openapi-fetch')).default;",
    'the client it is handed',
  ],
  loadedStream: [
    "import { noContent, type Authorized } from '../session';\nexport const f = async (a: Authorized) => [a, noContent, await import('../event-stream')];",
    'the client it is handed',
  ],
  handedClient: [
    "import type { Client } from 'openapi-fetch';\nimport type { components } from '../generated/v1';\nimport type { AdminPaths } from './paths';\nexport type F = [Client<AdminPaths>, components];",
    'the client it is handed',
  ],
  visibilityEvent: [
    "export function f(g: () => void) { document.addEventListener('visibilitychange', g); }",
    'listens for visibility',
  ],
  visibilityState: ['export function f() { return document.visibilityState; }', 'reads visibility'],
  hidden: ['export function f() { return document.hidden; }', 'reads visibility'],
  eventTarget: ['export function f() { return new EventTarget(); }', 'createChanges()'],
  listenerSet: ['export function f() { return new Set<() => void>(); }', 'createChanges()'],
  burstFrames: [
    "export function f(api: { bursts: { frames: (id: string) => unknown } }) { return api.bursts.frames('b'); }",
    'shown-memory.ts',
  ],
  burstFramesDestructured: [
    "export function f(api: { bursts: { frames: (id: string) => unknown } }) { const { bursts } = api; return bursts.frames('b'); }",
    'shown-memory.ts',
  ],
  burstFramesRenamed: [
    "export function f(api: { bursts: { frames: (id: string) => unknown } }) { const { bursts: b } = api; return b.frames('b'); }",
    'shown-memory.ts',
  ],
  burstFramesNested: [
    "export function f(api: { bursts: { frames: (id: string) => unknown } }) { const { bursts: { frames } } = api; return frames('b'); }",
    'shown-memory.ts',
  ],
  burstFramesFromBursts: [
    "export function f(api: { bursts: { frames: (id: string) => unknown } }) { const { frames } = api.bursts; return frames('b'); }",
    'shown-memory.ts',
  ],
  burstFramesAliased: [
    "export function f(api: { bursts: { frames: (id: string) => unknown } }) { const b = api.bursts; return b.frames('b'); }",
    'shown-memory.ts',
  ],
  burstFramesOfAlias: [
    "export function f(bursts: { frames: (id: string) => unknown }) { return bursts.frames('b'); }",
    'shown-memory.ts',
  ],
  focusRing: [
    "export function f() { return 'outline-none focus-visible:outline-focus'; }",
    'focus-ring utility',
  ],
  focusRingTemplate: [
    'export function f(x: string) { return `${x} outline-focus`; }',
    'focus-ring utility',
  ],
  focusVariant: [
    "export function f() { return { isFocusVisible: { true: 'a' } }; }",
    'focusVariantOf from',
  ],
  backdrop: ["export function f() { return 'grid glow-backdrop'; }", 'CentredPage'],
  press: ["export function f() { return 'rounded-full data-pressed:scale-95'; }", 'pressVariant ('],
  pressTemplate: [
    'export function f(x: string) { return `${x} active:scale-90`; }',
    'pressVariant (',
  ],
  pressBracket: ["export const f = 'group-data-[pressed]:scale-90';", 'pressVariant ('],
  whileTap: ['export const F = () => <motion.div whileTap={{ scale: 0.9 }} />;', 'pressVariant ('],
  startingScale: [
    "export function f() { return 'starting:scale-75 data-[state=seen]:scale-x-100'; }",
    'pressVariant (',
  ],
  glass: [
    "export function f() { return 'rounded-card glass-card'; }",
    'Card (src/shared/ui/Card.tsx)',
  ],
  glassFloat: [
    "export function f() { return 'rounded-full glass-float'; }",
    'Card (src/shared/ui/Card.tsx)',
  ],
  scalePressed: ["export const f = 'motion-safe:scale-(--scale-pressed)';", 'pressVariant ('],
  interactionData: [
    "export function f() { return 'rounded data-pressed:opacity-50'; }",
    'use its variants',
  ],
  interactionGroup: ["export const f = 'group-data-[selected]:text-accent';", 'use its variants'],
  interactionHas: ["export const f = 'flex has-focus-visible:ring';", 'use its variants'],
  interactionPseudo: ["export const f = 'bg-surface hover:bg-accent';", 'use its variants'],
  interactionActive: ["export const f = 'peer-active:opacity-50';", 'use its variants'],
  interactionTemplate: [
    'export function f(x: string) { return `${x} first:group-focus-visible:focus-ring`; }',
    'use its variants',
  ],
  appAttributes: [
    "export const f = 'data-selecting:touch-pan-y group-data-[live=loading]:block group-data-pending:block data-placeholder:text-fg-muted data-[placement=top]:origin-bottom group-aria-expanded:rotate-180 disabled:opacity-50';",
    'use its variants',
  ],
  attributeSelector: ["export const f = '[data-selected] .reaction-icon';", 'use its variants'],
  linkCopy: [
    "export const f = 'font-semibold text-accent outline-none focus-visible:focus-ring';",
    'use its variants',
  ],
  viewHook: ['export function useX() { return 1; }', 'exports no hook'],
  viewHookConst: ['export const useX = () => 1;', 'exports no hook'],
  viewHookSpecifier: ['function useX() { return 1; }\nexport { useX };', 'exports no hook'],
  pinnedContext: [
    "import { PinnedContext } from '../../shared/ui/pinned';\nexport const f = PinnedContext;",
    'Only the design page pins',
  ],
  usePinned: [
    "import { usePinned } from '../../shared/ui/pinned';\nexport const f = usePinned;",
    'Only a base component',
  ],
  pageImport: [
    "import { buttonStyles } from '../shared/ui/Button';\nexport const f = buttonStyles;",
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pageImportComponent: [
    "import { Button } from '../shared/ui/Button';\nexport const f = Button;",
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pageImportFeature: [
    "import { dayItem } from '../features/on-this-day/EarlierButton';\nexport const f = dayItem;",
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pageImportFeatureComponent: [
    "import { EarlierButton } from '../features/on-this-day/EarlierButton';\nexport const f = EarlierButton;",
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pageImportLogic: [
    "import { knobPlace } from '../shared/ui/knob-place';\nexport const f = knobPlace;",
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pageAttribute: [
    'export const F = () => <span data-pressed />;',
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pageRing: [
    'export const F = () => <span className="flex focus-ring" />;',
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pagePress: [
    'export const F = () => <span className="block press" />;',
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  pageWordPress: [
    "export const f = 'turns down a press while it plays';",
    'inside Pinned (src/design/Pinned.tsx)',
  ],
  motionDuration: ['export function f() { return { duration: 0.3 }; }', 'motionTiming()'],
  motionDelayTyped: ['export function f() { return { delay: 150 as const }; }', 'motionTiming()'],
  motionEase: ["export function f() { return { ease: 'easeOut' as const }; }", 'motionTiming()'],
  motionEasing: ["export function f() { return { easing: 'ease-in-out' }; }", 'motionTiming()'],
  motionCurve: ["export function f() { return 'cubic-bezier(0, 0, 1, 1)'; }", 'motionTiming()'],
  motionClass: [
    "export function f() { return 'transition-opacity duration-300'; }",
    'motionTiming()',
  ],
  motionEaseClass: [
    "export function f() { return 'transition-transform ease-out'; }",
    'motionTiming()',
  ],
  motionClassVariant: [
    'export const F = () => <div className="data-[a]:delay-[50ms] transition" />;',
    'motionTiming()',
  ],
  motionTransition: [
    'export const F = () => <m.div exit={{ opacity: 0, transition: { duration: 0.15 } }} />;',
    'motionTiming()',
  ],
  motionTokenClass: [
    "export function f() { return 'transition-opacity duration-(--duration-fast) ease-(--ease-sheet)'; }",
    'motionTiming()',
  ],
  motionRead: [
    'export function f(t: number) { return { duration: t, delay: t }; }',
    'motionTiming()',
  ],
  yearChangeRead: [
    'export function f(user: { storyYearChangeEnabled: boolean }) { return user.storyYearChangeEnabled; }',
    'src/shared/animations.ts',
  ],
  yearChangeDestructured: [
    'export function f({ storyYearChangeEnabled }: { storyYearChangeEnabled: boolean }) { return storyYearChangeEnabled; }',
    'src/shared/animations.ts',
  ],
  yearChangeWritten: [
    'export function f() { return { storyYearChangeEnabled: true }; }',
    'src/shared/animations.ts',
  ],
  openingRead: [
    'export function f(user: { storyOpeningEnabled: boolean }) { return user.storyOpeningEnabled; }',
    'src/shared/animations.ts',
  ],
  openingDestructured: [
    'export function f({ storyOpeningEnabled }: { storyOpeningEnabled: boolean }) { return storyOpeningEnabled; }',
    'src/shared/animations.ts',
  ],
  openingWritten: [
    'export function f() { return { storyOpeningEnabled: true }; }',
    'src/shared/animations.ts',
  ],
  reactionsRead: [
    'export function f(user: { storyReactionsEnabled: boolean }) { return user.storyReactionsEnabled; }',
    'src/shared/animations.ts',
  ],
  reactionsDestructured: [
    'export function f({ storyReactionsEnabled }: { storyReactionsEnabled: boolean }) { return storyReactionsEnabled; }',
    'src/shared/animations.ts',
  ],
  reactionsWritten: [
    'export function f() { return { storyReactionsEnabled: true }; }',
    'src/shared/animations.ts',
  ],
  newEffectRead: [
    'export function f(user: { storyClosingEnabled: boolean }) { return user.storyClosingEnabled; }',
    'src/shared/animations.ts',
  ],
  newEffectDestructured: [
    'export function f({ storyClosingEnabled }: { storyClosingEnabled: boolean }) { return storyClosingEnabled; }',
    'src/shared/animations.ts',
  ],
  pagedQuery: [
    "import { infiniteQueryOptions } from '@tanstack/react-query';\nexport const f = infiniteQueryOptions;",
    'pagedQuery (src/shared/paging.ts)',
  ],
  memoryGrid: [
    "export function f() { return 'grid grid-cols-3 gap-1 sm:grid-cols-4'; }",
    'MemoryGrid (src/shared/ui/MemoryGrid.tsx)',
  ],
  memoryGridTemplate: [
    'export function f(x: string) { return `${x} grid-cols-3 gap-1`; }',
    'MemoryGrid (src/shared/ui/MemoryGrid.tsx)',
  ],
  viewerCaption: [
    "export function f() { return 'flex min-h-11 items-center text-small font-semibold'; }",
    'ViewerCaption (src/shared/ui/ListViewer.tsx)',
  ],
  viewerCaptionTemplate: [
    'export function f(x: string) { return `${x} min-h-11 items-center text-small font-semibold`; }',
    'ViewerCaption (src/shared/ui/ListViewer.tsx)',
  ],
  selectNone: ["export function f() { return 'flex select-none gap-1'; }", 'src/app/base.css'],
  selectVariant: ["export const f = 'md:select-text';", 'src/app/base.css'],
  selectAllTemplate: [
    'export function f(x: string) { return `${x} select-all`; }',
    'src/app/base.css',
  ],
  selectAuto: ["export const f = 'select-auto';", 'src/app/base.css'],
  selectImportant: ["export const f = 'flex !select-none gap-1';", 'src/app/base.css'],
  selectImportantAfter: ["export const f = 'flex select-text! gap-1';", 'src/app/base.css'],
  userSelect: ["export const f = 'flex [user-select:none]';", 'src/app/base.css'],
  userDrag: ["export const f = 'block [-webkit-user-drag:none]';", 'src/app/base.css'],
  touchCallout: [
    "export function f() { return 'absolute [-webkit-touch-callout:none]'; }",
    'src/app/base.css',
  ],
  selectAllModule: [
    "import { useSelectAll } from './use-select-all';\nexport const f = useSelectAll;",
    'src/app/base.css',
  ],
  useForm: [
    "import { useForm } from 'react-hook-form';\nexport const f = useForm;",
    'useProblemForm',
  ],
  tailwindVariants: [
    "import { tv } from 'tailwind-variants';\nexport const f = tv;",
    'tv from src/shared/ui/tv.ts',
  ],
  tailwindVariantsLite: [
    "import { tv } from 'tailwind-variants/lite';\nexport const f = tv;",
    'tv from src/shared/ui/tv.ts',
  ],
  tailwindMerge: [
    "import { twMerge } from 'tailwind-merge';\nexport const f = twMerge;",
    'tv from src/shared/ui/tv.ts',
  ],
  tailwindVariantsMerge: [
    "import { cn } from 'tailwind-variants/merge';\nexport const f = cn;",
    'tv from src/shared/ui/tv.ts',
  ],
  tailwindVariantsUtils: [
    "import { cx } from 'tailwind-variants/utils';\nexport const f = cx;",
    'tv from src/shared/ui/tv.ts',
  ],
  tailwindMergeEs5: [
    "import { twMerge } from 'tailwind-merge/es5';\nexport const f = twMerge;",
    'tv from src/shared/ui/tv.ts',
  ],
  zodClassic: ["import { z } from 'zod';\nexport const f = z;", 'zod/mini'],
  zodV4: ["import { z } from 'zod/v4';\nexport const f = z;", 'zod/mini'],
  zodV3: ["import { z } from 'zod/v3';\nexport const f = z;", 'zod/mini'],
  zodCore: ["import { core } from 'zod/v4/core';\nexport const f = core;", 'zod/mini'],
  zodCompile: ["import { z } from 'zod/compile';\nexport const f = z;", 'zod/mini'],
  zodMiniItself: ["import { z } from 'zod/mini';\nexport const f = z;", 'zod/mini'],
  userEvent: [
    "import { userEvent } from '@testing-library/user-event';\nuserEvent.setup();",
    'user()',
  ],
  timers: [
    'export async function f() { await vi.advanceTimersByTimeAsync(1); }',
    'src/test/time.ts',
  ],
  runAll: ['export async function f() { await vi.runAllTimersAsync(); }', 'src/test/time.ts'],
  importTime: ['export const f = { a: 1 };', 'Module scope runs at import'],
  sharedWorkers: ['export function f() { vi.resetModules(); }', 'share a worker'],
  networkGlobal: [
    "export function f() { return fetch('/a'); }",
    'Only src/api/ talks to the network',
  ],
  networkProperty: [
    "export function f() { return window.fetch('/a'); }",
    'Only src/api/ talks to the network',
  ],
  catalogText: ['export const F = () => <p title="Hi" />;', 'from the catalog'],
  jsxText: ['export const F = () => <p>Hi</p>;', 'Strings not allowed in JSX'],
  autoFocus: ['export const F = () => <button autoFocus />;', 'The autoFocus prop'],
  effectImport: [
    "import { useEffect } from 'react';\nexport const f = useEffect;",
    'The UI has no effects',
  ],
  effectAlias: [
    "import { useLayoutEffect as later } from 'react';\nexport const f = later;",
    'The UI has no effects',
  ],
  effectNamespace: [
    "import * as R from 'react';\nexport const f = R.useInsertionEffect;",
    'The UI has no effects',
  ],
  effectExport: ["export { useEffectEvent } from 'react';", 'The UI has no effects'],
  effectMember: ['export const f = React.useEffect;', 'The UI has no effects'],
  aboveFloor: [
    'export function f() { return navigator.bluetooth.requestDevice({ acceptAllDevices: true }); }',
    'is not supported in',
  ],
  belowFloor: [
    'export function f(g: () => void) { return new ResizeObserver(g); }',
    'is not supported in',
  ],
  e2eName: [
    "export const f = (p: Page) => p.getByRole('button', { name: 'Sign in' });",
    'through text(...) from e2e/locale.ts',
  ],
  e2eNamePattern: [
    "export const f = (p: Page) => p.getByRole('link', { name: /^Hidden/ });",
    'through text(...) from e2e/locale.ts',
  ],
  e2eHeading: [
    "export const heading = { level: 1, name: 'Settings' } as const;",
    'through text(...) from e2e/locale.ts',
  ],
  e2eConst: [
    "export const notice = 'A new version is available';",
    'through text(...) from e2e/locale.ts',
  ],
  e2eText: [
    "export const f = (p: Page) => p.getByText('Saved');",
    'through text(...) from e2e/locale.ts',
  ],
  e2eLabel: [
    "export const f = (p: Page) => p.getByLabel('Password');",
    'through text(...) from e2e/locale.ts',
  ],
  e2eHasText: [
    "export const f = (p: Page) => p.locator('label', { hasText: 'Dark' });",
    'through text(...) from e2e/locale.ts',
  ],
  e2eToHaveText: [
    "export const f = (p: Page) => expect(p.getByRole('alert')).toHaveText('Wrong.');",
    'through text(...) from e2e/locale.ts',
  ],
  e2eCatalog: [
    "export const f = (p: Page) => p.getByRole('button', { name: text('login.submit') }).getByText(text('a'));",
    'through text(...) from e2e/locale.ts',
  ],
  e2eDataName: [
    "export const f = { name: 'webkit-iphone' };\nexport const g = (p: Page) => p.getByRole('row').getAttribute('name');",
    'through text(...) from e2e/locale.ts',
  ],
  playwrightTest: [
    "import { test } from '@playwright/test';\ntest('a', () => undefined);",
    'e2e/test.ts',
  ],
  fixtureTest: ["import { test } from './test';\ntest('a', () => undefined);", 'e2e/test.ts'],
  playwrightTypes: [
    "import { expect, type Page } from '@playwright/test';\nexport const f = (p: Page) => expect(p);",
    'e2e/test.ts',
  ],
  nativeButton: ['export const F = () => <button type="button" />;', 'wraps React Aria'],
  nativeInput: ['export const F = () => <input />;', 'wraps React Aria'],
  nativeSelect: ['export const F = () => <select />;', 'wraps React Aria'],
  nativeTextarea: ['export const F = () => <textarea />;', 'wraps React Aria'],
  motionButton: ['export const F = () => <motion.button />;', 'wraps React Aria'],
  roleButton: ['export const F = () => <div role="button" />;', 'wraps React Aria'],
  roleSwitch: ["export const F = () => <span role={'switch'} />;", 'wraps React Aria'],
  roleOption: ['export const F = () => <li role="option" />;', 'wraps React Aria'],
  onClick: ['export const F = (f: () => void) => <div onClick={f} />;', 'wraps React Aria'],
  onKeyDown: ['export const F = (f: () => void) => <m.li onKeyDown={f} />;', 'wraps React Aria'],
  componentControl: [
    'export const F = (f: () => void) => <Button onClick={f} onKeyDown={f} />;',
    'wraps React Aria',
  ],
  plainRole: ['export const F = () => <ul role="list" />;', 'wraps React Aria'],
  effectDestructured: [
    'export function f() { const { useLayoutEffect } = React; return useLayoutEffect; }',
    'The UI has no effects',
  ],
} as const;

type Snippet = keyof typeof snippets;

async function fires(filePath: string, snippet: Snippet) {
  const [code, message] = snippets[snippet];
  return (await messages(filePath, code)).some((text) => text.includes(message));
}

const checks: { filePath: string; allowed: readonly Snippet[] }[] = [];

function check(filePath: string, guarded: readonly Snippet[], allowed: readonly Snippet[]) {
  checks.push({ filePath, allowed });
  void describe(filePath, () => {
    for (const snippet of guarded)
      void test(`forbids ${snippet}`, async () => {
        assert.equal(await fires(filePath, snippet), true);
      });
    for (const snippet of allowed)
      void test(`allows ${snippet}`, async () => {
        assert.equal(await fires(filePath, snippet), false);
      });
  });
}

const effects: readonly Snippet[] = [
  'effectImport',
  'effectAlias',
  'effectNamespace',
  'effectExport',
  'effectMember',
  'effectDestructured',
];

const classVariants: readonly Snippet[] = [
  'tailwindVariants',
  'tailwindVariantsLite',
  'tailwindMerge',
  'tailwindVariantsMerge',
  'tailwindVariantsUtils',
  'tailwindMergeEs5',
];

const zodMini: readonly Snippet[] = ['zodClassic', 'zodV4', 'zodV3', 'zodCore', 'zodCompile'];

const animations: readonly Snippet[] = [
  'yearChangeRead',
  'yearChangeDestructured',
  'openingRead',
  'openingDestructured',
  'newEffectRead',
  'newEffectDestructured',
];

const motion: readonly Snippet[] = [
  'motionDuration',
  'motionDelayTyped',
  'motionEase',
  'motionEasing',
  'motionCurve',
  'motionClass',
  'motionEaseClass',
];

const selection: readonly Snippet[] = [
  'selectNone',
  'selectVariant',
  'selectAllTemplate',
  'selectAuto',
  'selectImportant',
  'selectImportantAfter',
  'userSelect',
  'userDrag',
  'touchCallout',
];

const interaction: readonly Snippet[] = [
  'linkCopy',
  'interactionData',
  'interactionGroup',
  'interactionHas',
  'interactionPseudo',
  'interactionActive',
  'interactionTemplate',
];

const controls: readonly Snippet[] = [
  'nativeButton',
  'nativeInput',
  'nativeSelect',
  'nativeTextarea',
  'motionButton',
  'roleButton',
  'roleSwitch',
  'roleOption',
  'onClick',
  'onKeyDown',
];

const page: readonly Snippet[] = [
  'pageImport',
  'pageImportFeature',
  'pageAttribute',
  'pageRing',
  'pagePress',
];

const routerContext: readonly Snippet[] = [
  'routerContextMember',
  'routerContextDestructured',
  'routerContextNested',
  'routerContextParameter',
  'routeContextMember',
  'routeContextImport',
];

const loadedClient: readonly Snippet[] = [
  'loadedClient',
  'templateClient',
  'loadedClientFile',
  'templateClientFile',
];
const ownClient: readonly Snippet[] = [
  'ownClient',
  'ownClientNamed',
  'ownPathClient',
  'ownClientFile',
  'ownClientPath',
];
const adminCast: readonly Snippet[] = [
  'castNever',
  'castUnknown',
  'castLiteral',
  'castTemplate',
  'castArgument',
  'castPath',
  'castPathAlias',
  'castPathAngle',
  'castPathKey',
  'castPathList',
];

const everyPath: readonly Snippet[] = [
  'everyPath',
  'everyPathNamespace',
  'everyPathExtension',
  'everyPathInline',
  'everyPathOfSession',
  'everyPathOfLoadedSession',
  'everyPathOfTemplateSession',
];

const viewHooks: readonly Snippet[] = ['viewHook', 'viewHookConst', 'viewHookSpecifier'];

const burstFrames: readonly Snippet[] = [
  'burstFrames',
  'burstFramesDestructured',
  'burstFramesRenamed',
  'burstFramesNested',
  'burstFramesFromBursts',
  'burstFramesAliased',
  'burstFramesOfAlias',
];

const everywhere: readonly Snippet[] = [
  ...burstFrames,
  ...effects,
  ...selection,
  ...motion,
  ...animations,
  ...classVariants,
  ...zodMini,
  'visibilityState',
  'hidden',
  'eventTarget',
  'listenerSet',
  'focusRing',
  'focusRingTemplate',
  'focusVariant',
  'backdrop',
  'press',
  'pressTemplate',
  'scalePressed',
  ...interaction,
  'glass',
  ...ownClient,
  ...loadedClient,
  'useForm',
  'pagedQuery',
  'memoryGrid',
  'memoryGridTemplate',
  'viewerCaption',
  'viewerCaptionTemplate',
  'userEvent',
  'timers',
  'runAll',
  'sharedWorkers',
];

check(
  'src/features/x/x.ts',
  [...everywhere, 'visibilityEvent', 'importTime', 'networkGlobal', 'networkProperty'],
  [
    'zodMiniItself',
    'appAttributes',
    'attributeSelector',
    'yearChangeWritten',
    'openingWritten',
    'startingScale',
    'motionTokenClass',
    'motionRead',
    'selectAllModule',
  ],
);
for (const file of ['src/features/admin/x.ts', 'src/features/admin/x/X.tsx'])
  check(
    file,
    [...routerContext, 'visibilityState', 'networkProperty', 'timers'],
    ['adminContextHook'],
  );
check(
  'src/features/admin/use-admin-context.ts',
  ['visibilityState', 'networkProperty'],
  routerContext,
);
check('src/features/x/x.ts', [], routerContext);
check('src/features/admin/x.test.ts', ['timers'], routerContext);
for (const file of ['src/shared/x.ts', 'src/shared/ui/X.tsx']) check(file, routerContext, []);
const contextReaders = ['use-browsing', 'use-paging', 'use-recovering', 'use-sign-out', 'use-user'];
void test('no shared file but the named readers may read the router context', async () => {
  const allowed = new Set<string>();
  for (const file of globSync('src/shared/**/*.{ts,tsx}').filter(
    (path) => !path.includes('.test.'),
  ))
    for (const snippet of routerContext) if (!(await fires(file, snippet))) allowed.add(file);
  assert.deepEqual(
    [...allowed].toSorted(),
    contextReaders.map((hook) => `src/shared/${hook}.ts`),
  );
});
for (const [file, home] of [
  ['src/features/admin/x.ts', 'src/features/admin/use-admin-context.ts'],
  ['src/shared/x.ts', 'lint/context-readers.json'],
] as const)
  void test(`${file} is pointed to ${home} for the router context`, async () => {
    for (const snippet of routerContext)
      for (const message of await messages(file, snippets[snippet][0]))
        assert.ok(message.includes(home), message);
  });
for (const hook of contextReaders)
  check(
    `src/shared/${hook}.ts`,
    ['visibilityState', 'networkProperty', 'zodClassic'],
    routerContext,
  );
check('src/shared/x.test.ts', ['timers'], routerContext);
check(
  'src/api/admin/x.ts',
  [
    ...ownClient,
    ...loadedClient,
    ...everyPath,
    ...adminCast,
    'networkGlobal',
    'networkProperty',
    'visibilityState',
    'importTime',
  ],
  ['handedClient', 'loadedStream', 'castData'],
);
check(
  'src/api/admin/paths.ts',
  [...ownClient, 'networkGlobal', 'networkProperty', 'zodClassic'],
  everyPath,
);
check('src/api/x.ts', ownClient, [...everyPath, ...adminCast]);
for (const file of ['src/api/client.ts', 'src/api/x.test.ts', 'src/test/x.test.ts'])
  check(file, ['zodClassic'], ownClient);
for (const file of ['src/shared/x.ts', 'src/shared/ui/X.tsx', 'src/app/x.ts', 'src/design/x.ts'])
  check(file, [...ownClient, ...loadedClient], []);
check(
  'src/features/x/X.tsx',
  [
    ...effects,
    'visibilityEvent',
    'catalogText',
    'jsxText',
    'glass',
    'press',
    'pressBracket',
    'whileTap',
    'scalePressed',
    ...interaction,
    'networkGlobal',
    'autoFocus',
    ...animations,
    ...motion,
    'motionClassVariant',
    'motionTransition',
    'pagedQuery',
    'memoryGrid',
    ...selection,
  ],
  ['importTime', 'motionTokenClass', 'selectAllModule', 'appAttributes', ...page],
);
check(
  'src/shared/paging.ts',
  [...effects, 'importTime', 'memoryGrid', 'useForm', 'networkGlobal'],
  ['pagedQuery'],
);
check(
  'src/shared/ui/MemoryGrid.tsx',
  [...effects, 'catalogText', 'glass', 'pagedQuery', 'networkGlobal'],
  ['memoryGrid', 'memoryGridTemplate'],
);
check(
  'src/shared/ui/ListViewer.tsx',
  [...effects, 'catalogText', 'glass', 'memoryGrid', 'networkGlobal'],
  ['viewerCaption', 'viewerCaptionTemplate'],
);
check(
  'src/shared/ui/Modal.tsx',
  [...effects, 'catalogText', 'glass', 'networkGlobal'],
  ['autoFocus'],
);
check(
  'src/features/x/x.test.ts',
  [...effects, ...interaction, 'visibilityEvent', 'timers', 'userEvent', 'networkGlobal'],
  ['importTime', 'attributeSelector', ...motion],
);
check(
  'src/api/x.ts',
  [...everywhere, 'visibilityEvent', 'importTime'],
  ['networkGlobal', 'networkProperty'],
);
check(
  'src/shared/listen.ts',
  [
    ...effects,
    'importTime',
    'sharedWorkers',
    'networkGlobal',
    'networkProperty',
    'focusRing',
    'useForm',
  ],
  ['visibilityEvent', 'visibilityState', 'hidden', 'eventTarget', 'listenerSet'],
);
check(
  'src/shared/listen.test.ts',
  [...effects, 'visibilityEvent', 'visibilityState', 'sharedWorkers', 'networkProperty', 'timers'],
  ['eventTarget', 'listenerSet', ...motion],
);
check(
  'src/shared/ui/tv.ts',
  [
    ...effects,
    ...zodMini,
    ...motion,
    ...interaction,
    'focusRing',
    'eventTarget',
    'sharedWorkers',
    'networkGlobal',
  ],
  [...classVariants, 'focusVariant', 'scalePressed', 'importTime'],
);
check(
  'src/shared/ui/tv.test.ts',
  [...effects, ...classVariants, ...zodMini, ...interaction, 'focusRing', 'timers'],
  ['focusVariant', 'scalePressed', ...motion],
);
check(
  'src/shared/ui/pinned.ts',
  [...effects, ...interaction, 'importTime', 'scalePressed', 'networkGlobal'],
  ['focusVariant'],
);
check(
  'src/shared/ui/CentredPage.tsx',
  [...effects, 'catalogText', 'glass', 'networkGlobal'],
  ['backdrop'],
);
for (const file of [
  'src/shared/ui/Card.tsx',
  'src/shared/ui/CloseButton.tsx',
  'src/shared/ui/Toast.tsx',
  'src/shared/ui/Pill.tsx',
])
  check(file, [...effects, 'catalogText', 'backdrop', 'focusRing', 'networkGlobal'], ['glass']);
check(
  'src/shared/ui/InfoButton.tsx',
  [...effects, 'catalogText', 'backdrop', 'glass', 'focusRing', 'networkGlobal'],
  [],
);
check(
  'src/shared/use-problem-form.ts',
  [...effects, 'importTime', 'userEvent', 'sharedWorkers', 'networkProperty', 'visibilityEvent'],
  ['useForm'],
);
check(
  'src/test/x.ts',
  [
    ...effects,
    'visibilityState',
    'eventTarget',
    'useForm',
    'sharedWorkers',
    'networkGlobal',
    'networkProperty',
  ],
  ['visibilityEvent', 'timers', 'runAll', 'userEvent', 'importTime', ...motion],
);
check(
  'src/design/X.tsx',
  [...effects, ...interaction, ...page, 'networkGlobal'],
  [
    'catalogText',
    'glass',
    'backdrop',
    'focusRing',
    'pageImportComponent',
    'pageImportFeatureComponent',
    'pageImportLogic',
    'pageWordPress',
    'appAttributes',
    'jsxText',
    'visibilityEvent',
    'eventTarget',
    'focusVariant',
    'press',
    ...animations,
    ...motion,
    ...selection,
    'memoryGrid',
    'viewerCaption',
  ],
);
check('src/design/x.ts', [...effects, ...burstFrames], ['importTime']);
for (const file of ['src/x.d.ts', 'src/i18n/locales/x.ts'])
  check(file, ['eventTarget'], ['importTime']);
check('src/features/on-this-day/shown-memory.ts', [...effects, 'importTime'], burstFrames);
for (const file of ['src/shared/animations.ts', 'src/features/settings/use-animation-switches.ts'])
  check(file, [...effects, 'importTime', 'focusRing', 'networkGlobal'], animations);
for (const file of ['src/features/x/x.ts', 'src/features/x/X.tsx', 'src/api/x.ts', 'src/app/x.ts'])
  check(file, ['aboveFloor'], ['belowFloor']);
for (const file of [
  'src/features/x/x.test.ts',
  'src/features/x/X.test.tsx',
  'src/test/x.ts',
  'src/design/X.tsx',
])
  check(file, [], ['aboveFloor']);
check('src/features/x/X.tsx', ['pinnedContext', 'usePinned', ...viewHooks], []);
for (const file of [
  'src/features/x/x.tsx',
  'src/features/x/use-x.ts',
  'src/features/x/X.test.tsx',
  'src/shared/ui/X.tsx',
])
  check(file, [], viewHooks);
for (const file of [
  'src/features/x/X.tsx',
  'src/app/X.tsx',
  'src/shared/ui/X.test.tsx',
  'src/design/X.tsx',
])
  check(file, controls, ['componentControl', 'plainRole']);
for (const file of [
  'src/shared/ui/X.tsx',
  'src/shared/ui/CentredPage.tsx',
  'src/shared/ui/MemoryGrid.tsx',
  'src/shared/ui/ListViewer.tsx',
  'src/shared/ui/Card.tsx',
  'src/shared/ui/CloseButton.tsx',
  'src/shared/ui/InfoButton.tsx',
  'src/shared/ui/Toast.tsx',
  'src/shared/ui/Pill.tsx',
])
  check(file, [], controls);
check('src/shared/ui/X.tsx', ['pinnedContext'], ['usePinned']);
check('src/app/X.tsx', ['pinnedContext'], ['usePinned']);
check('src/shared/ui/pinned.test.tsx', [], ['pinnedContext', 'usePinned']);
check('src/design/X.tsx', ['usePinned'], ['pinnedContext']);
check(
  'e2e/x.spec.ts',
  [
    'playwrightTest',
    'e2eName',
    'e2eNamePattern',
    'e2eHeading',
    'e2eText',
    'e2eConst',
    'e2eLabel',
    'e2eHasText',
    'e2eToHaveText',
  ],
  ['fixtureTest', 'playwrightTypes', 'aboveFloor', 'e2eCatalog', 'e2eDataName'],
);
check(
  'e2e/x.ts',
  [
    'e2eName',
    'e2eNamePattern',
    'e2eHeading',
    'e2eText',
    'e2eConst',
    'e2eLabel',
    'e2eHasText',
    'e2eToHaveText',
  ],
  ['e2eCatalog', 'e2eDataName'],
);
check('e2e/test.ts', [], ['playwrightTest', 'aboveFloor']);

void test('no stylesheet selects an interaction state', () => {
  const interaction =
    /\[data-(hovered|pressed|focus-visible|focused|selected)[\]=]|:(hover|focus|focus-visible|focus-within|active)\b/;
  const selecting = globSync('src/**/*.css').filter((file) =>
    interaction.test(readFileSync(file, 'utf8')),
  );
  assert.deepEqual(selecting, []);
});

interface Block {
  files?: unknown[];
  ignores?: string[];
  rules?: Record<string, unknown>;
}

interface Scoped extends Block {
  files: string[];
}

const listedRules = new Set([
  'no-restricted-syntax',
  'no-restricted-globals',
  'no-restricted-properties',
  'no-restricted-imports',
]);

function entries(rule: string, value: unknown) {
  const [severity, ...options] = (Array.isArray(value) ? value : [value]) as unknown[];
  if (value === undefined || severity === 0 || severity === 'off')
    return new Map<string, string | undefined>();
  if (!listedRules.has(rule)) return new Map([[rule, undefined]]);
  const listed =
    rule === 'no-restricted-imports'
      ? (options as { paths?: object[]; patterns?: object[] }[]).flatMap((option) => [
          ...(option.paths ?? []),
          ...(option.patterns ?? []),
        ])
      : (options as object[]);
  return new Map(
    listed.map((entry) => [JSON.stringify(entry), (entry as { message?: string }).message]),
  );
}

function examples(glob: string) {
  const braces = /^(.*)\{([^}]*)\}(.*)$/.exec(glob);
  const paths = braces
    ? (braces[2] ?? '').split(',').map((choice) => `${braces[1] ?? ''}${choice}${braces[3] ?? ''}`)
    : [glob];
  return paths.flatMap((path) => {
    const named = path.replaceAll('**', 'x').replaceAll('*', 'x');
    return /\.[a-z]+$/.test(named) ? [named] : [`${named}.ts`, `${named}.tsx`];
  });
}

const isView = (path: string) => /\/[A-Z][^/]*$/.test(path);
const matches = (path: string, glob: string) =>
  matchesGlob(path, glob) && (!glob.includes('/[A-Z]') || isView(path));
const within = (path: string, globs: readonly string[] = []) =>
  globs.some((glob) => matches(path, glob));

async function pins(snippet: Snippet, rule: string, message: string | undefined) {
  const [code, needle] = snippets[snippet];
  if (message !== undefined) return message.includes(needle);
  const found = await Promise.all(
    ['src/features/x/x.ts', 'src/features/x/X.tsx'].map((filePath) => reports(filePath, code)),
  );
  return found.flat().some((report) => report.ruleId === rule && report.message.includes(needle));
}

async function pinned(regions: ((path: string) => boolean)[], rule: string, message?: string) {
  for (const { filePath, allowed } of checks)
    if (regions.some((region) => region(filePath)))
      for (const snippet of allowed) if (await pins(snippet, rule, message)) return true;
  return false;
}

void test('every exemption has a pin', async () => {
  const config: string = new URL('../eslint.config.js', import.meta.url).href;
  const { default: blocks } = (await import(config)) as { default: Block[] };
  const own: Scoped[] = blocks.flatMap((block) =>
    block.files?.every((glob) => typeof glob === 'string' && glob.startsWith('src/'))
      ? [{ ...block, files: block.files as string[] }]
      : [],
  );
  const scopes = new Set(own.flatMap((block) => [...block.files, ...(block.ignores ?? [])]));
  const unpinned = new Set<string>();
  for (const path of [...scopes].flatMap(examples)) {
    const effective = (await eslint.calculateConfigForFile(path)) as Block | undefined;
    if (!effective) continue;
    const covering = own.filter((block) => within(path, block.files));
    const applying = covering.filter((block) => !within(path, block.ignores));
    for (const rule of guardRules) {
      const kept = entries(rule, effective.rules?.[rule]);
      const declares = (block: Scoped, key: string) => entries(rule, block.rules?.[rule]).has(key);
      const last = applying.findLast((block) => block.rules?.[rule] !== undefined);
      for (const [key, message] of covering.flatMap((block) => [
        ...entries(rule, block.rules?.[rule]),
      ])) {
        if (kept.has(key)) continue;
        const overridden =
          last !== undefined &&
          !declares(last, key) &&
          applying.slice(0, applying.indexOf(last)).some((block) => declares(block, key));
        const dropping = overridden ? [last] : [];
        const ignoring = covering.filter(
          (block) => declares(block, key) && within(path, block.ignores),
        );
        const regions = [
          ...dropping.map((block) => {
            const including = block.files.filter((glob) => matches(path, glob));
            return (pin: string) => within(pin, including) && !within(pin, block.ignores);
          }),
          ...ignoring.map((block) => {
            const excluding = (block.ignores ?? []).filter((glob) => matches(path, glob));
            return (pin: string) => within(pin, block.files) && within(pin, excluding);
          }),
        ];
        if (!(await pinned(regions, rule, message)))
          unpinned.add(
            `${[...dropping.flatMap((block) => block.files.filter((glob) => matches(path, glob))), ...ignoring.flatMap((block) => (block.ignores ?? []).filter((glob) => matches(path, glob)))].join(', ')}: ${rule} ${message ?? 'off'}`,
          );
      }
    }
  }
  assert.deepEqual([...unpinned], []);
});
