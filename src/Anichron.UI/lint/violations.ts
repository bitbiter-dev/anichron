import { cpSync, mkdirSync, mkdtempSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { after } from 'node:test';
import { cruise, type IConfiguration, type ICruiseResult } from 'dependency-cruiser';

const { forbidden } = createRequire(import.meta.url)(
  '../.dependency-cruiser.cjs',
) as IConfiguration;

const root = mkdtempSync(join(realpathSync(tmpdir()), 'cruised-'));
after(() => {
  rmSync(root, { recursive: true, force: true });
});

export async function violations(files: Record<string, string>, copied: string[] = []) {
  const dir = mkdtempSync(join(root, 'tree-'));
  for (const path of copied) cpSync(path, join(dir, path), { recursive: true });
  for (const [path, code] of Object.entries(files)) {
    mkdirSync(dirname(join(dir, path)), { recursive: true });
    writeFileSync(join(dir, path), code);
  }
  const { output } = await cruise(
    ['src'],
    { baseDir: dir, validate: true, ruleSet: { forbidden }, tsPreCompilationDeps: true },
    { extensions: ['.ts', '.tsx'] },
  );
  return (output as ICruiseResult).summary.violations.map(
    ({ rule, from, to }) => `${rule.name}: ${from} -> ${to}`,
  );
}
