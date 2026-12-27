import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { test } from 'node:test';
import ts from 'typescript';

const planted = (name: string) => resolve(`src/features/admin/work-queue/planted-${name}.ts`);

const header = [
  "import type { AdminClient } from '../../../api/admin/client';",
  "import { useAdminContext } from '../use-admin-context';",
  'export type Unused = AdminClient | ReturnType<typeof useAdminContext>;',
].join('\n');

const shapes = {
  named: 'export function f() { const { api } = useAdminContext(); return api.flashbacks; }',
  renamed: 'export function f(c: AdminClient) { return c.flashbacks; }',
  destructuredMember:
    'export function f(x: ReturnType<typeof useAdminContext>) { const { flashbacks } = x.api; return flashbacks; }',
  destructured:
    'export function f(api: AdminClient) { const { flashbacks } = api; return flashbacks; }',
};

const allowed =
  'export function f(c: AdminClient, x: ReturnType<typeof useAdminContext>) { const { users } = x.api; return [c.workItems, users, x.api.workers, useAdminContext().api.storageConfigs]; }';

const plantedCall = (name: string) => resolve(`src/api/admin/planted-${name}.ts`);

const callHeader = [
  "import type { Client } from 'openapi-fetch';",
  "import type { paths } from '../generated/v1';",
  "import type { AdminPaths } from './paths';",
  'export type Unused = Client<paths> | AdminPaths;',
].join('\n');

const outside = {
  media: "export const f = (c: Client<AdminPaths>) => c.GET('/api/v1/assets/soft-deleted', {});",
  profile: "export const f = (c: Client<AdminPaths>) => c.GET('/api/v1/users/me', {});",
  profileChange:
    "export const f = (c: Client<AdminPaths>) => c.PUT('/api/v1/users/me/language', { body: { language: null } });",
};

const inside = [
  "export const f = (c: Client<AdminPaths>) => [c.GET('/api/v1/admin/workers'), c.GET('/api/v1/users')];",
  "export const g = (c: Client<AdminPaths>, userId: string) => c.POST('/api/v1/users/{userId}/password-reset', { params: { path: { userId } } });",
  "export const h = (c: Client<AdminPaths>, userId: string) => c.GET('/api/v1/users/{userId}', { params: { path: { userId } } });",
  'export const all = (c: Client<paths>): Client<AdminPaths> => c;',
].join('\n');

const router = resolve('src/app/router.tsx');
const adminLoader = 'return deps.item ? linkedItem(api, ';
const readingMedia = `void api.flashbacks;\n      ${adminLoader}`;

const sources = new Map<string, string>([
  [router, readFileSync(router, 'utf8').replace(adminLoader, readingMedia)],
  ...Object.entries(outside).map(([name, code]): [string, string] => [
    plantedCall(name),
    `${callHeader}\n${code}\n`,
  ]),
  [plantedCall('inside'), `${callHeader}\n${inside}\n`],
  ...Object.entries(shapes).map(([name, code]): [string, string] => [
    planted(name),
    `${header}\n${code}\n`,
  ]),
  [planted('allowed'), `${header}\n${allowed}\n`],
]);

function compile() {
  const config = ts.getParsedCommandLineOfConfigFile(
    resolve('tsconfig.app.json'),
    { noEmit: true, incremental: false, tsBuildInfoFile: undefined },
    { ...ts.sys, onUnRecoverableConfigFileDiagnostic: () => undefined },
  );
  assert.ok(config);
  const host = ts.createCompilerHost(config.options);
  host.fileExists = (file) => sources.has(resolve(file)) || ts.sys.fileExists(file);
  host.readFile = (file) => sources.get(resolve(file)) ?? ts.sys.readFile(file);
  return ts.createProgram({
    rootNames: [...config.fileNames, ...sources.keys()],
    options: config.options,
    host,
  });
}

const program = compile();

function errors(path: string) {
  const file = program.getSourceFile(path);
  assert.ok(file, `${path} is in the program`);
  return program
    .getSemanticDiagnostics(file)
    .map(
      ({ code, messageText }) =>
        `TS${String(code)} ${ts.flattenDiagnosticMessageText(messageText, '\n')}`,
    );
}

for (const name of Object.keys(shapes))
  void test(`an admin screen reading a media area through ${name} fails to compile`, () => {
    assert.deepEqual(errors(planted(name)), [
      "TS2339 Property 'flashbacks' does not exist on type 'AdminClient'.",
    ]);
  });

void test('an admin screen reading the admin areas compiles', () => {
  assert.deepEqual(errors(planted('allowed')), []);
});

void test("an admin route's loader reading a media area fails to compile", () => {
  assert.deepEqual(errors(router), [
    "TS2339 Property 'flashbacks' does not exist on type 'AdminClient'.",
  ]);
});

for (const name of Object.keys(outside))
  void test(`an admin data call reaching past its own paths through ${name} fails to compile`, () => {
    assert.match(errors(plantedCall(name)).join('\n'), /^TS2345 /);
  });

void test('an admin data call to its own paths compiles', () => {
  assert.deepEqual(errors(plantedCall('inside')), []);
});
