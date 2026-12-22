import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { pathToFileURL } from 'node:url';
import { stripVTControlCharacters } from 'node:util';

interface Location {
  start: { line: number; column: number };
  end: { line: number; column: number };
}

interface Differ {
  diff(
    mutants: object[],
    coverage: object,
    report: object,
    files: ReadonlyMap<string, string>,
  ): unknown;
}

const source = 'export const on = true;\nexport const off = false;\n';

function mutant(id: string, line: number, replacement: string) {
  const location: Location = { start: { line, column: 18 }, end: { line, column: 22 } };
  return { id, mutatorName: 'BooleanLiteral', replacement, location };
}

async function installedDiffer(logged: string[]): Promise<Differ> {
  const require = createRequire(import.meta.url);
  const core = dirname(require.resolve('@stryker-mutator/core/package.json'));
  const module = (await import(
    pathToFileURL(join(core, 'dist/src/mutants/incremental-differ.js')).href
  )) as { IncrementalDiffer: new (...args: unknown[]) => Differ };
  const logger = {
    isInfoEnabled: () => true,
    isDebugEnabled: () => false,
    isTraceEnabled: () => false,
    info: (message: string) => logged.push(message),
    debug() {},
    trace() {},
    warn() {},
  };
  return new module.IncrementalDiffer(logger, { force: false }, { 'src/a.ts': { mutate: true } });
}

void test('the installed StrykerJS logs the reused count as the fixture StrykerLog reads', async () => {
  const logged: string[] = [];
  const differ = await installedDiffer(logged);
  const coverage = {
    testsById: new Map(),
    hasCoverage: false,
    addTest() {},
    addCoverage() {},
    forMutant: () => undefined,
  };
  const previous = {
    files: {
      'src/a.ts': {
        language: 'typescript',
        source,
        mutants: [{ ...mutant('1', 0, 'false'), status: 'Killed' }],
      },
    },
    testFiles: {},
  };

  differ.diff(
    [mutant('1', 0, 'false'), mutant('2', 1, 'true'), mutant('3', 1, 'undefined')].map(
      (current) => ({
        ...current,
        fileName: resolve('src/a.ts'),
      }),
    ),
    coverage,
    previous,
    new Map([['src/a.ts', source]]),
  );

  const fixture = readFileSync(new URL('./reused-count.fixture.txt', import.meta.url), 'utf8');
  assert.equal(stripVTControlCharacters(logged.join('\n')).split('\n').at(-1), fixture.trimEnd());
});
