import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { RunnerTestCase } from 'vitest';
import { unhandledErrors } from './unhandled-errors.ts';

function ran(filepath: string, state: 'pass' | 'fail' | 'skip' = 'pass') {
  return { name: `${filepath} ${state}`, file: { filepath }, result: { state } } as RunnerTestCase;
}

function serialised(path?: string, stack: unknown = 'TypeError: lost\n    at a.ts:1:1') {
  return Object.assign(Object.create(null) as object, {
    type: 'Unhandled Rejection',
    name: 'TypeError',
    message: 'lost',
    stack,
    toString: 'serialised',
    ...(path === undefined ? {} : { VITEST_TEST_PATH: path }),
  });
}

void test('fails each passed test of the file an error came from, with the error and its stack', () => {
  const first = ran('/a.test.ts');
  const second = ran('/a.test.ts');

  const { failed, unattributed } = unhandledErrors(
    [serialised('/a.test.ts')],
    [first, ran('/b.test.ts'), second],
  );

  const reason = 'Unhandled Rejection: TypeError: lost\n    at a.ts:1:1';
  assert.deepEqual(
    [...failed],
    [
      [first, reason],
      [second, reason],
    ],
  );
  assert.deepEqual(unattributed, []);
});

void test('leaves a test that failed or was skipped as it is', () => {
  const { failed } = unhandledErrors(
    [serialised('/a.test.ts')],
    [ran('/a.test.ts', 'fail'), ran('/a.test.ts', 'skip')],
  );

  assert.equal(failed.size, 0);
});

void test('joins the errors of one file into one failure', () => {
  const only = ran('/a.test.ts');

  const { failed } = unhandledErrors(
    [serialised('/a.test.ts'), serialised('/a.test.ts', 'RangeError: far')],
    [only],
  );

  assert.equal(
    failed.get(only),
    'Unhandled Rejection: TypeError: lost\n    at a.ts:1:1\nUnhandled Rejection: RangeError: far',
  );
});

void test('returns an error no passed test of this run can take, described without its stack when it has none', () => {
  const { failed, unattributed } = unhandledErrors(
    [serialised(), serialised('/b.test.ts', null), 'thrown text'],
    [ran('/a.test.ts')],
  );

  assert.equal(failed.size, 0);
  assert.deepEqual(unattributed, [
    'Unhandled Rejection: TypeError: lost\n    at a.ts:1:1',
    'Unhandled Rejection: TypeError: lost',
    'thrown text',
  ]);
});
