import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { after, test } from 'node:test';
import { cruise, type IConfiguration, type ICruiseResult } from 'dependency-cruiser';

const { forbidden } = createRequire(import.meta.url)(
  '../.dependency-cruiser.cjs',
) as IConfiguration;

const root = mkdtempSync(join(realpathSync(tmpdir()), 'design-reach-'));
after(() => {
  rmSync(root, { recursive: true, force: true });
});

const tree = {
  'src/features/x/use-x.ts': 'export function useX() { return 1; }',
  'src/features/x/Plain.tsx': 'export function Plain() { return null; }',
  'src/features/x/Hooked.tsx':
    "import { useX } from './use-x';\nexport function Hooked() { return useX(); }",
  'src/features/x/actions.tsx': 'export function useActions() { return [null]; }',
  'src/shared/ui/Base.tsx': 'export function Base() { return null; }',
};

async function violations(design: Record<string, string>) {
  const dir = mkdtempSync(join(root, 'tree-'));
  for (const [path, code] of Object.entries({ ...tree, ...design })) {
    mkdirSync(dirname(join(dir, path)), { recursive: true });
    writeFileSync(join(dir, path), code);
  }
  const { output } = await cruise(
    ['src'],
    { baseDir: dir, validate: true, ruleSet: { forbidden } },
    { extensions: ['.ts', '.tsx'] },
  );
  return (output as ICruiseResult).summary.violations.map(
    ({ rule, from, to }) => `${rule.name}: ${from} -> ${to}`,
  );
}

const page = (code: string) => violations({ 'src/design/Page.tsx': code });

void test('a page may import a feature view that reaches nothing of its feature', async () => {
  assert.deepEqual(await page("import { Plain } from '../features/x/Plain';\nPlain();"), []);
});

void test('a page importing a feature view that reaches its logic fails', async () => {
  assert.deepEqual(await page("import { Hooked } from '../features/x/Hooked';\nHooked();"), [
    'design-reaches-only-feature-views: src/design/Page.tsx -> src/features/x/use-x.ts',
  ]);
});

void test('a page importing a feature hook fails', async () => {
  assert.deepEqual(await page("import { useX } from '../features/x/use-x';\nuseX();"), [
    'design-reaches-only-feature-views: src/design/Page.tsx -> src/features/x/use-x.ts',
  ]);
});

void test('a page importing a hook from a feature file named in lower case fails', async () => {
  assert.deepEqual(
    await page("import { useActions } from '../features/x/actions';\nuseActions();"),
    ['design-reaches-only-feature-views: src/design/Page.tsx -> src/features/x/actions.tsx'],
  );
});

void test('the pinned entries may draw a base component through a sample', async () => {
  assert.deepEqual(
    await violations({
      'src/design/pinned-entries.tsx': "import { Sample } from './samples';\nSample();",
      'src/design/samples.tsx':
        "import { Base } from '../shared/ui/Base';\nexport function Sample() { return Base(); }",
    }),
    [],
  );
});

void test('the pinned entries reaching a feature view through a sample fails', async () => {
  assert.deepEqual(
    await violations({
      'src/design/pinned-entries.tsx': "import { Sample } from './samples';\nSample();",
      'src/design/samples.tsx':
        "import { Plain } from '../features/x/Plain';\nexport function Sample() { return Plain(); }",
    }),
    ['pins-reach-no-feature: src/design/pinned-entries.tsx -> src/features/x/Plain.tsx'],
  );
});
