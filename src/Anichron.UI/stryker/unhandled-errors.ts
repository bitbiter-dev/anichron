import type { RunnerTestCase } from 'vitest';

interface Serialised {
  type?: unknown;
  name?: unknown;
  message?: unknown;
  stack?: unknown;
  VITEST_TEST_PATH?: unknown;
}

function serialised(error: unknown): Serialised | undefined {
  return typeof error === 'object' && error !== null ? error : undefined;
}

function describe(error: unknown) {
  const fields = serialised(error);
  if (fields === undefined) return String(error);
  const { type, name, message, stack } = fields;
  const text = typeof stack === 'string' ? stack : `${String(name)}: ${String(message)}`;
  return `${String(type)}: ${text}`;
}

export function unhandledErrors(errors: readonly unknown[], tests: readonly RunnerTestCase[]) {
  const failed = new Map<RunnerTestCase, string>();
  const unattributed: string[] = [];
  for (const error of errors) {
    const description = describe(error);
    const path = serialised(error)?.VITEST_TEST_PATH;
    const from = tests.filter(
      (test) => test.result?.state === 'pass' && test.file.filepath === path,
    );
    if (from.length === 0) unattributed.push(description);
    for (const test of from) {
      const earlier = failed.get(test);
      failed.set(test, earlier === undefined ? description : `${earlier}\n${description}`);
    }
  }
  return { failed, unattributed };
}
