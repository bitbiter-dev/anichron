import assert from 'node:assert/strict';
import { globSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { everyDeclaration } from '../src/shared/ui/contrast.ts';

type Tokens = Map<string, Set<string>>;

const declaration = /[\w-]+:\s*[^;{}]*-gradient\([^;{}]*;/g;
const gradientUtility =
  /@apply[^;{}]*(?:[\s:](?:bg-(?:linear|radial|conic|gradient)|from|via|to)\b|-gradient\()[^;{}]*;/g;

function tokensOf(css: string): Tokens {
  const tokens: Tokens = new Map();
  for (const [name, value] of everyDeclaration(css))
    tokens.set(name, (tokens.get(name) ?? new Set()).add(value));
  return tokens;
}

function followsTheme(value: string, tokens: Tokens): boolean {
  if (/light-dark\(|currentcolor/i.test(value)) return true;
  return [...value.matchAll(/(?:var|theme)\(--([\w-]+)/g)].some(([, name = '']) => {
    const values = [...(tokens.get(name) ?? [])];
    return values.length > 1 || values.some((one) => followsTheme(one, tokens));
  });
}

export function staleGradients(css: string, tokens: Tokens) {
  const stale = [...css.matchAll(declaration)].filter(
    ([text]) => followsTheme(text, tokens) && !text.includes('var(--gradient-start)'),
  );
  return [...stale, ...css.matchAll(gradientUtility)]
    .map(({ index }) => css.slice(0, index).split('\n').length)
    .sort((one, other) => one - other);
}

const themed = tokensOf(
  '--plain: #000000; --ink: light-dark(#000000, #ffffff); --wash: color-mix(in srgb, var(--ink) 5%, transparent);',
);

const gradientOf = (colour: string) =>
  `a {\n  background: linear-gradient(${colour} 0%, transparent);\n}`;

void test('finds a gradient whose colour follows the theme, directly or through a token', () => {
  for (const colour of [
    'light-dark(#000000, #ffffff)',
    'var(--ink)',
    'var(--wash)',
    'currentColor',
    'currentcolor',
    '--theme(--ink)',
  ])
    assert.deepEqual(staleGradients(gradientOf(colour), themed), [2], colour);
});

void test('finds a gradient whose token follows the theme in any of its declarations', () => {
  const later = tokensOf('--ink: light-dark(#000000, #ffffff); b { --ink: #000000; }');
  const perBlock = tokensOf(
    "[data-theme='light'] { --ink: #000000; } [data-theme='dark'] { --ink: #ffffff; }",
  );
  for (const tokens of [later, perBlock])
    assert.deepEqual(staleGradients(gradientOf('var(--ink)'), tokens), [2]);
});

void test('finds a gradient made of utilities, which cannot take the token', () => {
  for (const utilities of [
    'bg-linear-to-b from-surface',
    'flex bg-radial',
    'dark:via-surface p-4',
    'p-4 bg-[linear-gradient(var(--color-surface),transparent)]',
  ])
    assert.deepEqual(staleGradients(`a {\n  @apply ${utilities};\n}`, themed), [2], utilities);
});

void test('lets a gradient through that uses the token or has the same colours in both themes', () => {
  const css = `
    a { background: linear-gradient(var(--ink) var(--gradient-start), transparent); }
    b { background: linear-gradient(var(--plain), var(--undeclared)); }
    c { background: var(--ink); }
    d { @apply photo-lit bg-surface; }
  `;
  assert.deepEqual(staleGradients(css, themed), []);
});

void test('every CSS gradient that follows the theme uses --gradient-start, or Safari 17.5 keeps its old colours', () => {
  const sheets = globSync('src/**/*.css').map(
    (path) => [path, readFileSync(path, 'utf8')] as const,
  );
  const tokens = tokensOf(sheets.map(([, css]) => css).join('\n'));
  const found = sheets.flatMap(([path, css]) =>
    staleGradients(css, tokens).map((line) => `${path}:${String(line)}`),
  );
  assert.deepEqual(found, []);
});
