// Usage: node scripts/ui-mutation-scope.mjs <file>...  (in src/Anichron.UI)
//
// Prints each <file> that stryker.config.json's mutate list leaves out, matched
// as StrykerJS's ProjectReader matches it: minimatch over resolved paths, no
// dot files, entries in order, a `!` entry taking files out again. minimatch
// is the one @stryker-mutator/core depends on.
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';

const ui = createRequire(path.resolve('package.json'));
const core = createRequire(ui.resolve('@stryker-mutator/core/package.json'));
const { minimatch } = core('minimatch');
const { mutate } = JSON.parse(readFileSync('stryker.config.json', 'utf8'));

const matches = (file, pattern) => minimatch(path.resolve(file), path.resolve(pattern), { dot: false });

for (const file of process.argv.slice(2)) {
  const taken = mutate.reduce(
    (inScope, entry) => (entry.startsWith('!') ? inScope && !matches(file, entry.slice(1)) : inScope || matches(file, entry)),
    false,
  );
  if (!taken) console.log(file);
}
