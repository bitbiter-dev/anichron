const contextReaders = require('./lint/context-readers.json');

const testCode = ['^src/test/', '\\.test\\.tsx?$'];

/** @type {import('dependency-cruiser').IConfiguration} */
module.exports = {
  forbidden: [
    {
      name: 'features-are-isolated',
      comment: 'features/X never imports features/Y.',
      severity: 'error',
      from: { path: '^src/features/([^/]+)/' },
      to: { path: '^src/features/', pathNot: '^src/features/$1/' },
    },
    {
      name: 'shared-and-api-stay-below-features',
      comment: 'shared/ and api/ never import features/ or app/.',
      severity: 'error',
      from: { path: '^src/(shared|api)/' },
      to: { path: '^src/(features|app)/' },
    },
    {
      name: 'only-app-imports-features',
      comment: 'Only app/ and the design page import a feature; a feature imports only itself.',
      severity: 'error',
      from: { pathNot: '^src/(app|features|design)/' },
      to: { path: '^src/features/' },
    },
    {
      name: 'design-reaches-only-feature-views',
      comment:
        'The design page reaches nothing of a feature but its view files, so it shows a feature view without its logic.',
      severity: 'error',
      from: { path: '^src/design/' },
      to: {
        path: '^src/features/',
        pathNot: '^src/features/.+/[A-Z][^/]*\\.tsx$',
        reachable: true,
      },
    },
    {
      name: 'pins-reach-no-feature',
      comment:
        'A pinned entry draws only base components, so no pin is fed into a feature view (ADR 0029).',
      severity: 'error',
      from: { path: '^src/design/pinned-entries\\.tsx$' },
      to: { path: '^src/features/', reachable: true },
    },
    {
      name: 'admin-calls-no-media',
      comment:
        'The admin role reads no media (ADR 0033): an admin screen imports only api/admin/, problem and the generated types, so it cannot name the full ApiClient, and nothing of app/, whose hooks hold it.',
      severity: 'error',
      from: { path: '^src/features/admin/', pathNot: testCode },
      to: {
        path: '^src/(api|app)/',
        pathNot: '^src/api/(admin/[^/]+|problem|generated/(limits|v1))(\\.d)?\\.ts$',
      },
    },
    {
      name: 'admin-api-stays-admin',
      comment:
        'The admin role reads no media (ADR 0033): an admin data call imports only its own area and what every data call shares.',
      severity: 'error',
      from: { path: '^src/api/admin/', pathNot: testCode },
      to: {
        path: '^src/',
        pathNot:
          '^src/api/(admin/[^/]+|event-stream|gone|problem|session|generated/(limits|v1))\\.ts$',
      },
    },
    {
      name: 'admin-shows-no-media',
      comment:
        'The admin role reads no media (ADR 0033): an admin screen reaches no component that shows a picture or video, and no shared hook that calls for one.',
      severity: 'error',
      from: { path: '^src/features/admin/', pathNot: testCode },
      to: {
        path: `^src/shared/((library-visit|media|${contextReaders.media.join('|')})\\.ts|ui/(BlurhashCanvas|DayCircle|PlayerControls|PlayerDialog|PopFrame|ProxyImage|ThumbnailLink)\\.tsx)$`,
        reachable: true,
      },
    },
    {
      name: 'no-circular',
      comment: 'No import cycles.',
      severity: 'error',
      from: {},
      to: { circular: true },
    },
    {
      name: 'production-imports-no-test-code',
      comment: 'Production code never imports test code.',
      severity: 'error',
      from: { path: '^src/', pathNot: testCode },
      to: { path: testCode },
    },
    {
      name: 'only-the-design-page-imports-it',
      comment: 'The dev-only design page (src/design/) is never part of the app.',
      severity: 'error',
      from: { path: '^src/', pathNot: ['^src/design/', ...testCode] },
      to: { path: '^src/design/' },
    },
    {
      name: 'logic-imports-no-views',
      comment: 'A .ts file never imports a .tsx file, so logic stays out of views (ADR 0014).',
      severity: 'error',
      from: { path: '\\.ts$', pathNot: testCode },
      to: { path: '\\.tsx$' },
    },
  ],
  options: {
    doNotFollow: { path: 'node_modules' },
    tsPreCompilationDeps: true,
    tsConfig: { fileName: 'tsconfig.app.json' },
    enhancedResolveOptions: {
      exportsFields: ['exports'],
      conditionNames: ['import', 'require', 'node', 'default', 'types'],
      extensions: ['.ts', '.tsx', '.js', '.json'],
    },
  },
};
