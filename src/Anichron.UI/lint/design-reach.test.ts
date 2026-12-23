import assert from 'node:assert/strict';
import { test } from 'node:test';
import { violations } from './violations.ts';

const tree = {
  'src/features/x/use-x.ts': 'export function useX() { return 1; }',
  'src/features/x/Plain.tsx': 'export function Plain() { return null; }',
  'src/features/x/Hooked.tsx':
    "import { useX } from './use-x';\nexport function Hooked() { return useX(); }",
  'src/features/x/actions.tsx': 'export function useActions() { return [null]; }',
  'src/shared/ui/Base.tsx': 'export function Base() { return null; }',
};

const cruised = (design: Record<string, string>) => violations({ ...tree, ...design });
const page = (code: string) => cruised({ 'src/design/Page.tsx': code });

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
    await cruised({
      'src/design/pinned-entries.tsx': "import { Sample } from './samples';\nSample();",
      'src/design/samples.tsx':
        "import { Base } from '../shared/ui/Base';\nexport function Sample() { return Base(); }",
    }),
    [],
  );
});

void test('the pinned entries reaching a feature view through a sample fails', async () => {
  assert.deepEqual(
    await cruised({
      'src/design/pinned-entries.tsx': "import { Sample } from './samples';\nSample();",
      'src/design/samples.tsx':
        "import { Plain } from '../features/x/Plain';\nexport function Sample() { return Plain(); }",
    }),
    ['pins-reach-no-feature: src/design/pinned-entries.tsx -> src/features/x/Plain.tsx'],
  );
});
