import { existsSync, readFileSync } from 'node:fs';
import { relative } from 'node:path';
import { strykerPlugins as vitestPlugins } from '@stryker-mutator/vitest-runner';

interface Position {
  line: number;
  column: number;
}

export interface Hint {
  file: string;
  start: Position;
  end: Position;
  mutatorName: string;
  replacement: string;
  killer: string;
}

export interface MutantRunOptions {
  activeMutant: {
    location: { start: Position; end: Position };
    mutatorName: string;
    replacement?: string;
  };
  sandboxFileName: string;
  testFilter?: readonly string[];
}

interface TestRunner {
  init?(): Promise<void>;
  dryRun(options: unknown): Promise<unknown>;
  mutantRun(options: MutantRunOptions): Promise<{ status: string }>;
  capabilities(): unknown;
  dispose?(): Promise<void>;
}

function key(file: string, start: Position, end: Position, mutatorName: string, replacement = '') {
  return JSON.stringify([
    file,
    start.line,
    start.column,
    end.line,
    end.column,
    mutatorName,
    replacement,
  ]);
}

export class KillerFirst {
  readonly #inner: TestRunner;
  readonly #root: string;
  readonly #killers: Map<string, string>;

  constructor(inner: TestRunner, hints: readonly Hint[], root: string) {
    this.#inner = inner;
    this.#root = root;
    this.#killers = new Map(
      hints.map((hint) => [
        key(hint.file, hint.start, hint.end, hint.mutatorName, hint.replacement),
        hint.killer,
      ]),
    );
  }

  init() {
    return this.#inner.init?.();
  }

  dryRun(options: unknown) {
    return this.#inner.dryRun(options);
  }

  capabilities() {
    return this.#inner.capabilities();
  }

  dispose() {
    return this.#inner.dispose?.();
  }

  async mutantRun(options: MutantRunOptions) {
    const killer = this.#killerOf(options);
    if (killer !== undefined) {
      const hinted = await this.#inner.mutantRun({ ...options, testFilter: [killer] });
      if (hinted.status === 'killed') return hinted;
    }
    return this.#inner.mutantRun(options);
  }

  #killerOf({ activeMutant, sandboxFileName, testFilter }: MutantRunOptions) {
    const { location, mutatorName, replacement } = activeMutant;
    const file = relative(this.#root, sandboxFileName).replaceAll('\\', '/');
    const killer = this.#killers.get(
      key(file, location.start, location.end, mutatorName, replacement),
    );
    return killer !== undefined && testFilter?.includes(killer) === true ? killer : undefined;
  }
}

export function readHints(path: string): Hint[] {
  return existsSync(path) ? (JSON.parse(readFileSync(path, 'utf8')) as Hint[]) : [];
}

interface Injector {
  injectFunction(factory: unknown): TestRunner;
}

const vitest = (vitestPlugins as readonly { name: string; factory: unknown }[]).find(
  (plugin) => plugin.name === 'vitest',
);

function createKillerFirst(injector: Injector, options: { killerFirst: { hints: string } }) {
  if (vitest === undefined)
    throw new Error('@stryker-mutator/vitest-runner has no "vitest" test runner');
  return new KillerFirst(
    injector.injectFunction(vitest.factory),
    readHints(options.killerFirst.hints),
    process.cwd(),
  );
}
createKillerFirst.inject = ['$injector', 'options'] as const;

export const strykerPlugins = [
  { kind: 'TestRunner', name: 'vitest-killer-first', factory: createKillerFirst },
];

export const strykerValidationSchema = {
  properties: {
    killerFirst: {
      type: 'object',
      additionalProperties: false,
      required: ['hints'],
      properties: {
        hints: {
          description: 'The file of hinted killers the UiMutation tool writes, relative to the UI.',
          type: 'string',
        },
      },
    },
  },
};
