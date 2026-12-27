import assert from 'node:assert/strict';
import { test } from 'node:test';
import { staticLeaks } from './static-leaks.ts';

function plan(fileName: string, line: number, isStatic: boolean, coveredBy: string[]) {
  return { mutant: { fileName, location: { start: { line } }, static: isStatic, coveredBy } };
}

void test('names the tests that cover each static mutant’s line, once each, with one-based lines', () => {
  const leaks = staticLeaks(
    {
      mutantPlans: [
        plan('/ui/src/b.ts', 9, true, ['b.test.ts#second', 'b.test.ts#first']),
        plan('/ui/src/b.ts', 9, true, ['b.test.ts#first', 'c.test.ts#third']),
        plan('/ui/src/a.ts', 1, true, ['b.test.ts#first']),
      ],
    },
    '/ui',
  );

  assert.deepEqual(leaks, [
    'src/a.ts:2, covered by',
    '  b.test.ts#first',
    'src/b.ts:10, covered by',
    '  b.test.ts#first',
    '  b.test.ts#second',
    '  c.test.ts#third',
  ]);
});

void test('passes module scope and runtime coverage', () => {
  const leaks = staticLeaks(
    { mutantPlans: [plan('/ui/src/tv.ts', 3, true, []), plan('/ui/src/a.ts', 3, false, ['t'])] },
    '/ui',
  );

  assert.deepEqual(leaks, []);
});
