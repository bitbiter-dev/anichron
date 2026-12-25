import assert from 'node:assert/strict';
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

const sources = new Map<string, string>([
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

function errors(name: string) {
  const file = program.getSourceFile(planted(name));
  assert.ok(file, `planted-${name}.ts is in the program`);
  return program
    .getSemanticDiagnostics(file)
    .map(
      ({ code, messageText }) =>
        `TS${String(code)} ${ts.flattenDiagnosticMessageText(messageText, '\n')}`,
    );
}

for (const name of Object.keys(shapes))
  void test(`an admin screen reading a media area through ${name} fails to compile`, () => {
    assert.deepEqual(errors(name), [
      "TS2339 Property 'flashbacks' does not exist on type 'AdminClient'.",
    ]);
  });

void test('an admin screen reading the admin areas compiles', () => {
  assert.deepEqual(errors('allowed'), []);
});
