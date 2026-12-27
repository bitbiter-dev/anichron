import assert from 'node:assert/strict';
import { globSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { declarations } from '../src/shared/ui/contrast.ts';

const declaration = /[\w-]+:\s*[^;{}]*-gradient\([^;{}]*;/g;

function followsTheme(value: string, tokens: Map<string, string>): boolean {
  if (value.includes('light-dark(')) return true;
  return [...value.matchAll(/var\(--([\w-]+)/g)].some(([, name = '']) =>
    followsTheme(tokens.get(name) ?? '', tokens),
  );
}

export function staleGradients(css: string, tokens: Map<string, string>) {
  return [...css.matchAll(declaration)]
    .filter(([text]) => followsTheme(text, tokens) && !text.includes('var(--gradient-start)'))
    .map(({ index }) => css.slice(0, index).split('\n').length);
}

const themed = declarations(
  '--plain: #000000; --ink: light-dark(#000000, #ffffff); --wash: color-mix(in srgb, var(--ink) 5%, transparent);',
);

void test('finds a gradient whose colour follows the theme, directly or through a token', () => {
  for (const colour of ['light-dark(#000000, #ffffff)', 'var(--ink)', 'var(--wash)'])
    assert.deepEqual(
      staleGradients(`a {\n  background: linear-gradient(${colour} 0%, transparent);\n}`, themed),
      [2],
    );
});

void test('lets a gradient through that starts at the token or has the same colours in both themes', () => {
  const css = `
    a { background: linear-gradient(var(--ink) var(--gradient-start), transparent); }
    b { background: linear-gradient(var(--plain), var(--undeclared)); }
    c { background: var(--ink); }
  `;
  assert.deepEqual(staleGradients(css, themed), []);
});

void test('every gradient that follows the theme starts at --gradient-start, or Safari 17.5 keeps its old colours', () => {
  const sheets = globSync('src/**/*.css').map(
    (path) => [path, readFileSync(path, 'utf8')] as const,
  );
  const tokens = declarations(sheets.map(([, css]) => css).join('\n'));
  const found = sheets.flatMap(([path, css]) =>
    staleGradients(css, tokens).map((line) => `${path}:${String(line)}`),
  );
  assert.deepEqual(found, []);
});
