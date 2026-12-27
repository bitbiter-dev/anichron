import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { pathToFileURL } from 'node:url';

interface Executor {
  validateResultCompleted(result: object): void;
}

async function installedExecutor(logged: string[]): Promise<Executor> {
  const require = createRequire(import.meta.url);
  const core = dirname(require.resolve('@stryker-mutator/core/package.json'));
  const module = (await import(
    pathToFileURL(join(core, 'dist/src/process/3-dry-run-executor.js')).href
  )) as { DryRunExecutor: new (...args: unknown[]) => Executor };
  const logger = { error: (message: string) => logged.push(message) };
  return new module.DryRunExecutor(undefined, logger);
}

const failed = (name: string, failureMessage: string) => ({ name, status: 1, failureMessage });

const results = {
  failed: {
    status: 'complete',
    tests: [
      failed('a page > shows its title', 'Error: no title\n    at page.test.tsx:4:2'),
      { name: 'a page > shows its text', status: 0 },
      failed('a burst opens', 'Error: Test timed out in 20000ms.'),
    ],
  },
  timeout: { status: 'timeout' },
  error: { status: 'error', errorMessage: 'An error occurred outside of a test run: Error: late' },
};

for (const [kind, result] of Object.entries(results)) {
  void test(`the installed StrykerJS logs an initial run that ended in "${kind}" as the fixture StrykerLog reads`, async () => {
    const logged: string[] = [];
    const executor = await installedExecutor(logged);

    assert.throws(() => {
      executor.validateResultCompleted(result);
    });

    const fixture = readFileSync(
      new URL(`./initial-run-${kind}.fixture.txt`, import.meta.url),
      'utf8',
    );
    assert.equal(logged.join('\n'), fixture.trimEnd());
  });
}
