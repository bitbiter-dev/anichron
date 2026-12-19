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

const feature = {
  'src/features/x/use-x.ts': 'export function useX() { return 1; }',
  'src/features/x/Plain.tsx': 'export function Plain() { return null; }',
  'src/features/x/Hooked.tsx':
    "import { useX } from './use-x';\nexport function Hooked() { return useX(); }",
  'src/features/x/actions.tsx': 'export function useActions() { return [null]; }',
};

async function reaches(page: string) {
  const files = { ...feature, 'src/design/Page.tsx': page };
  const dir = mkdtempSync(join(root, 'case-'));
  for (const [path, code] of Object.entries(files)) {
    mkdirSync(dirname(join(dir, path)), { recursive: true });
    writeFileSync(join(dir, path), code);
  }
  const { output } = await cruise(
    ['src'],
    { baseDir: dir, validate: true, ruleSet: { forbidden } },
    { extensions: ['.ts', '.tsx'] },
  );
  return (output as ICruiseResult).summary.violations
    .filter(({ rule }) => rule.name === 'design-reaches-only-feature-views')
    .map(({ to }) => to);
}

void test('a page may import a feature view that reaches nothing of its feature', async () => {
  assert.deepEqual(await reaches("import { Plain } from '../features/x/Plain';\nPlain();"), []);
});

void test('a page importing a feature view that reaches its logic fails', async () => {
  assert.deepEqual(await reaches("import { Hooked } from '../features/x/Hooked';\nHooked();"), [
    'src/features/x/use-x.ts',
  ]);
});

void test('a page importing a feature hook fails', async () => {
  assert.deepEqual(await reaches("import { useX } from '../features/x/use-x';\nuseX();"), [
    'src/features/x/use-x.ts',
  ]);
});

void test('a page importing a hook from a feature file named in lower case fails', async () => {
  assert.deepEqual(
    await reaches("import { useActions } from '../features/x/actions';\nuseActions();"),
    ['src/features/x/actions.tsx'],
  );
});
