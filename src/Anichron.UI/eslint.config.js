import js from '@eslint/js';
import compat from 'eslint-plugin-compat';
import jsxA11y from 'eslint-plugin-jsx-a11y';
import react from 'eslint-plugin-react';
import reactHooks from 'eslint-plugin-react-hooks';
import { defineConfig, globalIgnores } from 'eslint/config';
import globals from 'globals';
import tseslint from 'typescript-eslint';
import contextReaders from './lint/context-readers.json' with { type: 'json' };
import stryker from './stryker.config.json' with { type: 'json' };

const textAttributes = [
  'title',
  'placeholder',
  'aria-label',
  'aria-description',
  'aria-placeholder',
  'aria-roledescription',
  'aria-valuetext',
];
const attributePattern = (names) => `/^(${names.join('|')})$/`;
const networkGlobals = ['fetch', 'EventSource', 'XMLHttpRequest', 'WebSocket'];
const onlyApi = (name) => ({
  name,
  message: `Only src/api/ talks to the network, and src/api/admin/ only through the client it is handed; call it instead of ${name}.`,
});
const sharedWorkers = {
  object: 'vi',
  property: 'resetModules',
  message:
    'Test files share a worker (isolate: false), so a reset registry reaches every later file. Import a fresh copy with a query instead.',
};
const catalogText = [
  `JSXAttribute[name.name=${attributePattern(textAttributes)}] > Literal`,
  `JSXAttribute[name.name="alt"] > Literal[value!=""]`,
  `JSXAttribute[name.name=${attributePattern(['alt', ...textAttributes])}] > JSXExpressionContainer > :matches(Literal, TemplateLiteral)`,
].map((selector) => ({
  selector,
  message: 'A user-visible attribute takes its text from the catalog through t(...).',
}));
const mutated = stryker.mutate.filter((glob) => !glob.startsWith('!'));
const notMutated = stryker.mutate
  .filter((glob) => glob.startsWith('!'))
  .map((glob) => glob.slice(1));
const moduleScope =
  ':matches(Program, ExportNamedDeclaration) > VariableDeclaration > VariableDeclarator';
const typed = ':matches(TSAsExpression, TSSatisfiesExpression)';
const importTime = [
  moduleScope,
  `${moduleScope} > ${typed}`,
  `${moduleScope} > ${typed} > ${typed}`,
]
  .flatMap((parent) => [
    `${parent} > :function`,
    `${parent} > :matches(ObjectExpression, ArrayExpression, TemplateLiteral, Literal[raw=/^['"]/], Literal[value=true], Literal[value=false])`,
    `${parent} > :matches(CallExpression, NewExpression) :matches(ObjectExpression, ArrayExpression, TemplateLiteral, Literal[raw=/^['"]/], :function)`,
  ])
  .map((selector) => ({
    selector,
    message:
      'Module scope runs at import, so its mutants are static and run every test (docs/mutation-testing.md). Use a function declaration, or build the value in a function.',
  }));

const classes = (pattern) =>
  [`Literal[value=${pattern}]`, `TemplateElement[value.raw=${pattern}]`].join(', ');
const only = (message) => (selector) => ({ selector, message });
const interactionNames = 'hovered|pressed|focus-visible|focused|selected';
const interactionVariant = `(^|[\\s:])([a-z]+-)*(data-\\[?(${interactionNames})(=[^\\]]*)?\\]?|hover|focus|focus-visible|focus-within|active):`;
const pinnedProvider = 'Render the real component inside Pinned (src/design/Pinned.tsx).';
const pageGuards = [
  classes('/(^|[\\s:])focus-ring[a-z-]*(\\s|$)|--scale-pressed/'),
  `JSXAttribute[name.name="className"] :matches(${classes('/(^|[\\s:])press(-inner)?(\\s|$)/')})`,
  `JSXAttribute[name.name=/^data-(${interactionNames})$/]`,
].map(only(pinnedProvider));
const effectHooks = ['useEffect', 'useLayoutEffect', 'useInsertionEffect', 'useEffectEvent'];
const effectHook = `/^(${effectHooks.join('|')})$/`;
const noEffects =
  'The UI has no effects (docs/adr/0021-no-effects-in-the-ui.md). Outside state goes in a store under the store contract; data in TanStack Query; a reaction to the user in its handler; a DOM node in a stable ref callback from a store; app lifetime in startApp (src/app/start-app.ts).';
const intrinsic = ':matches([name.name=/^[a-z]/], [name.object.name=/^(m|motion)$/])';
const widgetRoles =
  'button|checkbox|combobox|gridcell|link|listbox|menu|menubar|menuitem|menuitemcheckbox|menuitemradio|option|radio|radiogroup|scrollbar|searchbox|slider|spinbutton|switch|tab|tablist|textbox|tree|treegrid|treeitem';
const loads = (module) => [
  `ImportExpression[source.value=${module}]`,
  `ImportExpression[source.quasis.0.value.raw=${module}]`,
];
const buildsClient =
  'The API client is built in src/api/client.ts alone; a data call goes through the client it is handed.';
const syntaxGuards = {
  ownClient: loads('/(^|\\u002F)openapi-fetch(\\u002F|$)/').map(only(buildsClient)),
  controls: [
    `JSXOpeningElement${intrinsic}:matches([name.name=/^(button|input|select|textarea)$/], [name.property.name=/^(button|input|select|textarea)$/])`,
    `JSXOpeningElement${intrinsic} > JSXAttribute[name.name="role"] > Literal[value=/^(${widgetRoles})$/]`,
    `JSXOpeningElement${intrinsic} > JSXAttribute[name.name="role"] > JSXExpressionContainer > Literal[value=/^(${widgetRoles})$/]`,
    `JSXOpeningElement${intrinsic} > JSXAttribute[name.name=/^on(Click|KeyDown|KeyUp|KeyPress)$/]`,
  ].map(
    only(
      'An interactive control is a base component in src/shared/ui/, which wraps React Aria (ADR 0018); render one.',
    ),
  ),
  effects: [
    `MemberExpression[object.name="React"][property.name=${effectHook}]`,
    `VariableDeclarator[init.name="React"] > ObjectPattern > Property[key.name=${effectHook}]`,
  ].map(only(noEffects)),
  visibility: ['Literal[value="visibilitychange"]'].map(
    only('Only src/shared/listen.ts listens for visibility; use onVisible or onVisibilityChange.'),
  ),
  notifiers: [
    'NewExpression[callee.name="EventTarget"]',
    'NewExpression[callee.name="Set"][typeArguments.params.0.type="TSFunctionType"]',
  ].map(only('A change notifier is createChanges() from src/shared/listen.ts.')),
  burstFrames: [
    'MemberExpression[object.property.name="bursts"][property.name="frames"]',
    'MemberExpression[object.name="bursts"][property.name="frames"]',
    'ObjectPattern > Property[key.name="bursts"]',
    'VariableDeclarator[init.property.name="bursts"]',
  ].map(
    only("A burst's frames are read once, in src/features/on-this-day/shown-memory.ts; use it."),
  ),
  focusRing: [classes('/\\boutline-focus\\b/')].map(
    only('The focus ring is the focus-ring utility (src/app/focus.css).'),
  ),
  focusVariant: ['Property[key.name="isFocusVisible"]'].map(
    only('A tv focus state is focusVariant or focusVariantOf from src/shared/ui/tv.ts.'),
  ),
  backdrop: [classes('/\\bglow-backdrop\\b/')].map(
    only('A standalone screen is CentredPage (src/shared/ui/CentredPage.tsx).'),
  ),
  press: [
    classes('/(pressed|active)\\]?:scale-/'),
    classes('/--scale-pressed/'),
    'JSXAttribute[name.name="whileTap"]',
  ].map(only('A press-in is pressVariant (src/shared/ui/tv.ts).')),
  interaction: [classes(`/${interactionVariant}/`)].map(
    only(
      "Interaction state reaches a look only through the style function: use its variants (focusVariant, pressVariant in src/shared/ui/tv.ts) with the component's state.",
    ),
  ),
  glass: [classes('/\\bglass-(card|float)\\b/')].map(
    only(
      'A glass panel is Card (src/shared/ui/Card.tsx) and a round glass button is glassButton (src/shared/ui/CloseButton.tsx); the files exempt from this guard keep their own.',
    ),
  ),
  animations: [
    'MemberExpression[property.name=/^story\\w+Enabled$/]',
    'ObjectPattern > Property[key.name=/^story\\w+Enabled$/]',
  ].map(
    only('Whether an effect plays is src/shared/animations.ts; read it there, not from the user.'),
  ),
  motion: [
    ...[
      'Property[key.name=/^(duration|delay)$/] > Literal[raw=/^[\\d.]/]',
      'Property[key.name=/^(ease|easing)$/] > Literal',
    ].flatMap((literal) => [literal, literal.replace(' > ', ` > ${typed} > `)]),
    'Literal[value=/^(linear|cubic-bezier)\\(/]',
    classes(
      '/(^|[\\s:])((duration|delay)-(\\d|\\[)|ease-(\\[|(in|out|in-out|linear|initial)(\\s|$)))/',
    ),
  ].map(
    only(
      'Motion timing is a token in src/shared/ui/tokens.css: read it through motionTiming() (src/shared/ui/motion-timing.ts), or as a duration-(--token) or ease-(--token) class.',
    ),
  ),
  selection: [
    classes('/(^|[\\s:!])select-(none|text|all|auto)!?(\\s|$)/'),
    classes('/touch-callout|user-select|user-drag/'),
  ].map(
    only(
      'A long press selects, drags and calls out nothing, except in text fields and pre; that lives in src/app/base.css.',
    ),
  ),
  memoryGrid: [classes('/(^|\\s)grid-cols-3\\s+gap-1(\\s|$)/')].map(
    only('A grid of memory tiles is MemoryGrid (src/shared/ui/MemoryGrid.tsx).'),
  ),
  viewerCaption: [
    classes('/(^|\\s)min-h-11\\s+items-center\\s+text-small\\s+font-semibold(\\s|$)/'),
  ].map(only('A viewer title line is ViewerCaption (src/shared/ui/ListViewer.tsx).')),
};

const visibilityProperties = ['visibilityState', 'hidden'].map((property) => ({
  object: 'document',
  property,
  message: 'Only src/shared/listen.ts reads visibility; use isVisible.',
}));
const timerProperties = [
  'advanceTimersByTime',
  'advanceTimersByTimeAsync',
  'runAllTimers',
  'runAllTimersAsync',
].map((property) => ({
  object: 'vi',
  property,
  message: 'Advance the clock through src/test/time.ts, which runs it inside act().',
}));
const networkProperties = ['window', 'globalThis', 'self'].flatMap((object) =>
  networkGlobals.map((name) => ({ object, property: name, message: onlyApi(name).message })),
);
const adminContext =
  'An admin screen reaches the API only through useAdminContext (src/features/admin/use-admin-context.ts), which holds the admin client alone (ADR 0033).';
const sharedContext =
  'A shared hook takes what it needs as a parameter, so an admin screen reaches no media through it (ADR 0033). One that must read the router context is named in lint/context-readers.json: under "media" when it calls for media, which refuses it to an admin screen.';
const contextProperties = (message) =>
  ['context', 'useRouteContext'].map((property) => ({ property, message }));
const contextImports = (message) => [
  { name: '@tanstack/react-router', importNames: ['useRouteContext'], message },
];
const adminCall =
  'An admin data call goes through the client it is handed, a Client<AdminPaths> (src/api/admin/paths.ts), which knows only the admin paths (ADR 0033). A cast could name another path, so only those to the types in adminCasts (eslint.config.js) pass.';
const adminCallImports = [
  { regex: '(^|/)generated/v1(\\.[a-z]+)*$', importNames: ['paths'], message: adminCall },
  { regex: '(^|/)session(\\.[a-z]+)*$', importNames: ['createSession'], message: adminCall },
];
const cast = ':matches(TSAsExpression, TSTypeAssertion)';
const adminCasts = [
  'type="TSStringKeyword"',
  'typeName.name=/^(const|WorkItem|WorkItemGroup)$/',
  'elementType.typeName.name="WorkItemGroup"',
];
const adminCallSyntax = [
  'TSImportType',
  ...loads('/session/'),
  `${cast}${adminCasts.map((type) => `:not([typeAnnotation.${type}])`).join('')}`,
  `${cast}[typeAnnotation.typeName.name!="const"] > :matches(Literal, TemplateLiteral).expression`,
  `CallExpression[callee.object.name="client"] > ${cast}.arguments`,
].map(only(adminCall));
const propertyGuards = { visibility: visibilityProperties, timers: timerProperties };

const importGuards = {
  ownClient: [
    {
      regex: '(^|/)openapi-fetch(/|$)',
      importNames: ['default', 'createPathBasedClient'],
      message: buildsClient,
    },
  ],
  effects: [{ name: 'react', importNames: effectHooks, message: noEffects }],
  useForm: [
    {
      name: 'react-hook-form',
      importNames: ['useForm'],
      message: 'A form is useProblemForm (src/shared/use-problem-form.ts).',
    },
  ],
  classVariants: [
    {
      regex: '^(tailwind-variants|tailwind-merge)(/|$)',
      message: 'Class variants and merging are tv from src/shared/ui/tv.ts.',
    },
  ],
  pagedQuery: [
    {
      name: '@tanstack/react-query',
      importNames: ['infiniteQueryOptions'],
      message: 'A keyset-paged query is pagedQuery (src/shared/paging.ts).',
    },
  ],
  zodMini: [{ regex: '^zod(/(?!mini$)|$)', message: 'Schemas use zod/mini.' }],
  pinnedContext: [
    {
      regex: '(^|/)pinned$',
      importNames: ['PinnedContext'],
      message: 'Only the design page pins a state, through Pinned (src/design/Pinned.tsx).',
    },
  ],
  usePinned: [
    {
      regex: '(^|/)pinned$',
      importNames: ['usePinned'],
      message:
        'Only a base component in src/shared/ui/ or src/app/ takes the pinned state; render one.',
    },
  ],
  userEvent: [
    {
      name: '@testing-library/user-event',
      message: 'Type and click through user() from src/test/time.ts, which advances fake timers.',
    },
  ],
};

const viewHooks = [
  'ExportNamedDeclaration > FunctionDeclaration[id.name=/^use[A-Z]/]',
  'ExportNamedDeclaration > VariableDeclaration > VariableDeclarator[id.name=/^use[A-Z]/]',
  'ExportSpecifier[exported.name=/^use[A-Z]/]',
].map(
  only(
    'A feature file named in capitals is a view and exports no hook, so the design page reaches no logic through it (.dependency-cruiser.cjs). Move the hook to a .ts file, or to a lower-case .tsx if it returns JSX.',
  ),
);

const guarded = (guards, exempt) =>
  Object.entries(guards)
    .filter(([name]) => !exempt.includes(name))
    .flatMap(([, entries]) => entries);

function syntax({ mutated = false, view = false, adminCalls = false, exempt = [] } = {}) {
  return [
    'error',
    ...catalogText,
    ...(mutated ? importTime : []),
    ...(view ? viewHooks : []),
    ...(adminCalls ? adminCallSyntax : []),
    ...guarded(syntaxGuards, exempt),
  ];
}

function properties({ api = false, context, exempt = [] } = {}) {
  return [
    'error',
    sharedWorkers,
    ...(api ? [] : networkProperties),
    ...(context ? contextProperties(context) : []),
    ...guarded(propertyGuards, exempt),
  ];
}

function imports({ context, adminCalls = false, exempt = [] } = {}) {
  const entries = [
    ...guarded(importGuards, exempt),
    ...(context ? contextImports(context) : []),
    ...(adminCalls ? adminCallImports : []),
  ];
  return [
    'error',
    {
      paths: entries.filter((entry) => 'name' in entry),
      patterns: entries.filter((entry) => 'regex' in entry),
    },
  ];
}

const source = ['src/**/*.{ts,tsx}'];
const api = ['src/api/**/*.{ts,tsx}'];
const adminApi = ['src/api/admin/**/*.{ts,tsx}'];
const sharedContextReaders = Object.values(contextReaders)
  .flat()
  .map((name) => `src/shared/${name}.ts`);
const listenModule = ['src/shared/listen.ts'];
const testSupport = ['src/test/**'];
const tests = ['src/**/*.test.{ts,tsx}'];
const specs = ['e2e/**/*.spec.ts'];
const e2e = ['e2e/**/*.ts', 'upgrade/**/*.ts'];
const e2eText = [
  'CallExpression[callee.property.name="getByRole"] > ObjectExpression > Property[key.name="name"] > Literal',
  'ObjectExpression:has(> Property[key.name="level"]) > Property[key.name="name"] > Literal',
  'Property[key.name=/^(hasText|hasNotText)$/] > Literal',
  'CallExpression[callee.property.name=/^(getBy(Text|Label|Placeholder|AltText|Title)|to(Have|Contain)Text|toHaveAccessibleName)$/] > Literal.arguments',
  'VariableDeclarator > Literal[value=/^[A-Z].* /]',
].map((selector) => ({
  selector,
  message:
    'An E2E check reads what the user sees from the catalog through text(...) from e2e/locale.ts. Of the texts held apart from their use, lint sees only a capitalised phrase in a constant; the others are left to review.',
}));

export default defineConfig([
  globalIgnores([
    'dist',
    'coverage',
    'reports',
    '.stryker-tmp',
    'playwright-report',
    'test-results',
    'src/api/generated',
  ]),
  {
    files: ['**/*.{ts,tsx}'],
    extends: [js.configs.recommended, tseslint.configs.strictTypeChecked],
    languageOptions: {
      parserOptions: { projectService: true, tsconfigRootDir: import.meta.dirname },
    },
    rules: {
      '@typescript-eslint/no-empty-object-type': [
        'error',
        { allowInterfaces: 'with-single-extends' },
      ],
      '@typescript-eslint/only-throw-error': [
        'error',
        {
          allow: [
            { from: 'package', package: '@tanstack/router-core', name: 'Redirect' },
            { from: 'package', package: '@tanstack/router-core', name: 'NotFoundError' },
          ],
          allowRethrowing: true,
        },
      ],
    },
  },
  {
    files: source,
    extends: [reactHooks.configs.flat.recommended, jsxA11y.flatConfigs.strict],
    plugins: { react },
    languageOptions: { globals: globals.browser },
    settings: { react: { version: 'detect' } },
    rules: {
      'react/jsx-no-literals': ['error', { noStrings: true, ignoreProps: true }],
      'no-restricted-syntax': syntax(),
      'no-restricted-globals': ['error', ...networkGlobals.map(onlyApi)],
      'no-restricted-properties': properties(),
      'no-restricted-imports': imports(),
    },
  },
  {
    files: source,
    ignores: [...tests, ...testSupport, 'src/design/**'],
    extends: [compat.configs['flat/recommended']],
  },
  {
    files: specs,
    rules: {
      'no-restricted-imports': [
        'error',
        {
          paths: [
            {
              name: '@playwright/test',
              importNames: ['test'],
              message: 'A spec takes test from e2e/test.ts.',
            },
          ],
        },
      ],
    },
  },
  {
    files: e2e,
    rules: { 'no-restricted-syntax': ['error', ...e2eText] },
  },
  {
    files: mutated,
    ignores: [...notMutated, 'src/shared/ui/tv.ts'],
    rules: { 'no-restricted-syntax': syntax({ mutated: true }) },
  },
  {
    files: ['src/features/**/[A-Z]*.tsx'],
    ignores: tests,
    rules: { 'no-restricted-syntax': syntax({ view: true }) },
  },
  {
    files: tests,
    rules: { 'no-restricted-syntax': syntax({ exempt: ['motion'] }) },
  },
  {
    files: ['src/shared/ui/**/*.tsx'],
    ignores: tests,
    rules: { 'no-restricted-syntax': syntax({ exempt: ['controls'] }) },
  },
  {
    files: api,
    ignores: adminApi,
    rules: {
      'no-restricted-globals': 'off',
      'no-restricted-properties': properties({ api: true }),
    },
  },
  {
    files: ['src/api/client.ts', 'src/api/**/*.test.ts'],
    rules: { 'no-restricted-imports': imports({ exempt: ['ownClient'] }) },
  },
  {
    files: ['src/features/admin/**/*.{ts,tsx}'],
    ignores: [...tests, 'src/features/admin/use-admin-context.ts'],
    rules: {
      'no-restricted-properties': properties({ context: adminContext }),
      'no-restricted-imports': imports({ context: adminContext }),
    },
  },
  {
    files: adminApi,
    ignores: ['src/api/admin/paths.ts'],
    rules: { 'no-restricted-imports': imports({ adminCalls: true }) },
  },
  {
    files: adminApi,
    ignores: ['src/api/admin/paths.ts', ...tests],
    rules: { 'no-restricted-syntax': syntax({ mutated: true, adminCalls: true }) },
  },
  {
    files: ['src/shared/**/*.{ts,tsx}'],
    ignores: [...tests, ...sharedContextReaders],
    rules: {
      'no-restricted-properties': properties({ context: sharedContext }),
      'no-restricted-imports': imports({ context: sharedContext }),
    },
  },
  {
    files: listenModule,
    rules: {
      'no-restricted-syntax': syntax({ mutated: true, exempt: ['visibility', 'notifiers'] }),
      'no-restricted-properties': properties({ context: sharedContext, exempt: ['visibility'] }),
    },
  },
  {
    files: ['src/shared/listen.test.ts'],
    rules: { 'no-restricted-syntax': syntax({ exempt: ['notifiers', 'motion'] }) },
  },
  {
    files: ['src/shared/ui/tv.ts'],
    rules: { 'no-restricted-syntax': syntax({ exempt: ['focusVariant', 'press'] }) },
  },
  {
    files: ['src/shared/ui/tv.test.ts'],
    rules: { 'no-restricted-syntax': syntax({ exempt: ['focusVariant', 'press', 'motion'] }) },
  },
  {
    files: ['src/app/**'],
    rules: { 'no-restricted-imports': imports({ exempt: ['usePinned'] }) },
  },
  {
    files: ['src/shared/ui/**'],
    ignores: ['src/shared/ui/pinned.test.tsx'],
    rules: { 'no-restricted-imports': imports({ context: sharedContext, exempt: ['usePinned'] }) },
  },
  {
    files: ['src/shared/ui/pinned.test.tsx'],
    rules: { 'no-restricted-imports': imports({ exempt: ['usePinned', 'pinnedContext'] }) },
  },
  {
    files: ['src/shared/ui/pinned.ts'],
    rules: { 'no-restricted-syntax': syntax({ mutated: true, exempt: ['focusVariant'] }) },
  },
  {
    files: ['src/shared/ui/tv.ts'],
    rules: {
      'no-restricted-imports': imports({ context: sharedContext, exempt: ['classVariants'] }),
    },
  },
  {
    files: ['src/shared/ui/CentredPage.tsx'],
    rules: { 'no-restricted-syntax': syntax({ exempt: ['controls', 'backdrop'] }) },
  },
  {
    files: ['src/shared/ui/MemoryGrid.tsx'],
    rules: { 'no-restricted-syntax': syntax({ exempt: ['controls', 'memoryGrid'] }) },
  },
  {
    files: ['src/shared/ui/ListViewer.tsx'],
    rules: { 'no-restricted-syntax': syntax({ exempt: ['controls', 'viewerCaption'] }) },
  },
  {
    files: ['src/shared/paging.ts'],
    rules: { 'no-restricted-imports': imports({ context: sharedContext, exempt: ['pagedQuery'] }) },
  },
  {
    files: [
      'src/shared/ui/Card.tsx',
      'src/shared/ui/CloseButton.tsx',
      'src/shared/ui/Toast.tsx',
      'src/shared/ui/Pill.tsx',
    ],
    rules: { 'no-restricted-syntax': syntax({ exempt: ['controls', 'glass'] }) },
  },
  {
    files: ['src/features/on-this-day/shown-memory.ts'],
    rules: { 'no-restricted-syntax': syntax({ mutated: true, exempt: ['burstFrames'] }) },
  },
  {
    files: ['src/shared/animations.ts', 'src/features/settings/use-animation-switches.ts'],
    rules: { 'no-restricted-syntax': syntax({ mutated: true, exempt: ['animations'] }) },
  },
  {
    files: ['src/shared/ui/Modal.tsx'],
    rules: { 'jsx-a11y/no-autofocus': 'off' },
  },
  {
    files: ['src/shared/use-problem-form.ts'],
    rules: { 'no-restricted-imports': imports({ context: sharedContext, exempt: ['useForm'] }) },
  },
  {
    files: testSupport,
    rules: {
      'no-restricted-syntax': syntax({ exempt: ['visibility', 'motion'] }),
      'no-restricted-properties': properties({ exempt: ['timers'] }),
      'no-restricted-imports': imports({ exempt: ['userEvent', 'ownClient'] }),
    },
  },
  {
    files: ['src/design/**'],
    rules: {
      'react/jsx-no-literals': 'off',
      'no-restricted-syntax': [
        'error',
        ...syntaxGuards.ownClient,
        ...syntaxGuards.controls,
        ...syntaxGuards.effects,
        ...syntaxGuards.interaction,
        ...syntaxGuards.burstFrames,
        ...pageGuards,
      ],
      'no-restricted-imports': [
        'error',
        {
          paths: imports({ exempt: ['pinnedContext'] })[1].paths,
          patterns: [
            ...imports({ exempt: ['pinnedContext'] })[1].patterns,
            {
              regex: '^\\.\\./(shared/ui|app|features/.+)/[A-Z][A-Za-z]*$',
              importNamePattern: '^(?![A-Z])',
              caseSensitive: true,
              message: `The page imports only components from a view. ${pinnedProvider}`,
            },
          ],
        },
      ],
    },
  },
  {
    files: ['src/**/*.tsx'],
    rules: {
      complexity: ['error', 4],
      'max-depth': ['error', 2],
    },
  },
]);
