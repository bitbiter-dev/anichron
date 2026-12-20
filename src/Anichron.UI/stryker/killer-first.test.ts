import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { KillerFirst, readHints, type Hint, type MutantRunOptions } from './killer-first.ts';

interface Fixture {
  hint: Hint;
  mutantRun: MutantRunOptions & { cwd: string };
}

function fixture(): Fixture {
  return JSON.parse(
    readFileSync(new URL('./killer-first.fixture.json', import.meta.url), 'utf8'),
  ) as Fixture;
}

function runner(...statuses: string[]) {
  const filters: (readonly string[] | undefined)[] = [];
  return {
    filters,
    init: () => Promise.resolve(),
    dryRun: () => Promise.resolve({ status: 'complete' }),
    capabilities: () => ({ reloadEnvironment: true }),
    dispose: () => Promise.resolve(),
    mutantRun(options: MutantRunOptions) {
      filters.push(options.testFilter);
      return Promise.resolve({ status: statuses[filters.length - 1] ?? 'survived' });
    },
  };
}

void test('runs the captured mutant’s hinted killer alone, and stops at its kill', async () => {
  const { hint, mutantRun } = fixture();
  const inner = runner('killed');

  const result = await new KillerFirst(inner, [hint], mutantRun.cwd).mutantRun(mutantRun);

  assert.deepEqual(result, { status: 'killed' });
  assert.deepEqual(inner.filters, [
    ['src/shared/chunks.test.ts#sendInChunks > sends no empty chunk after a full one'],
  ]);
});

void test('runs the whole covering set after a hinted killer that does not kill, and returns its result', async () => {
  const { hint, mutantRun } = fixture();
  const inner = runner('survived', 'timeout');

  const result = await new KillerFirst(inner, [hint], mutantRun.cwd).mutantRun(mutantRun);

  assert.deepEqual(result, { status: 'timeout' });
  assert.deepEqual(inner.filters, [[hint.killer], mutantRun.testFilter]);
});

void test('runs the whole covering set when the hinted killer no longer covers the mutant', async () => {
  const { hint, mutantRun } = fixture();
  const inner = runner('killed');
  const testFilter = mutantRun.testFilter?.filter((id) => id !== hint.killer);

  await new KillerFirst(inner, [hint], mutantRun.cwd).mutantRun({ ...mutantRun, testFilter });

  assert.deepEqual(inner.filters, [testFilter]);
});

void test('runs every test of an uncovered mutant, which has no filter', async () => {
  const { hint, mutantRun } = fixture();
  const inner = runner('killed');

  await new KillerFirst(inner, [hint], mutantRun.cwd).mutantRun({
    ...mutantRun,
    testFilter: undefined,
  });

  assert.deepEqual(inner.filters, [undefined]);
});

for (const [what, change] of [
  ['file', (hint: Hint) => ({ ...hint, file: 'src/shared/chunks.test.ts' })],
  ['start line', (hint: Hint) => ({ ...hint, start: { ...hint.start, line: 15 } })],
  ['start column', (hint: Hint) => ({ ...hint, start: { ...hint.start, column: 23 } })],
  ['end line', (hint: Hint) => ({ ...hint, end: { ...hint.end, line: 15 } })],
  ['end column', (hint: Hint) => ({ ...hint, end: { ...hint.end, column: 41 } })],
  ['mutator', (hint: Hint) => ({ ...hint, mutatorName: 'ConditionalExpression' })],
  ['replacement', (hint: Hint) => ({ ...hint, replacement: 'false' })],
] as const) {
  void test(`takes no hint for another mutant: its ${what} differs`, async () => {
    const { hint, mutantRun } = fixture();
    const inner = runner('killed');

    await new KillerFirst(inner, [change(hint)], mutantRun.cwd).mutantRun(mutantRun);

    assert.deepEqual(inner.filters, [mutantRun.testFilter]);
  });
}

void test('reads no hints when the file is missing, and the hints the tool wrote otherwise', () => {
  const { hint } = fixture();
  const directory = mkdtempSync(join(tmpdir(), 'killer-first-'));
  const file = join(directory, 'hints.json');

  try {
    assert.deepEqual(readHints(file), []);
    writeFileSync(file, JSON.stringify([hint]));
    assert.deepEqual(readHints(file), [hint]);
  } finally {
    rmSync(directory, { recursive: true });
  }
});

void test('forwards the rest of the runner’s calls to the vitest runner', async () => {
  const inner = runner();
  const killerFirst = new KillerFirst(inner, [], '/ui');

  await killerFirst.init();
  assert.deepEqual(await killerFirst.dryRun({}), { status: 'complete' });
  assert.deepEqual(killerFirst.capabilities(), { reloadEnvironment: true });
  await killerFirst.dispose();
});
