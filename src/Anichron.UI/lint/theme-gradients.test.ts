import assert from 'node:assert/strict';
import { globSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { everyDeclaration } from '../src/shared/ui/contrast.ts';

interface Token {
  values: Set<string>;
  // Whether some theme leaves it undeclared, so that a fallback stands in for it there.
  onlyThemed: boolean;
}
type Tokens = Map<string, Token>;

const declaration = /[\w-]+:\s*[^;{}]*;/g;
const gradientUtility =
  /@apply[^;{}]*(?:[\s:](?:bg-(?:linear|radial|conic|gradient)|from|via|to)\b|-gradient\()[^;{}]*;/g;

function declaredInEveryTheme(css: string) {
  const names = new Set<string>();
  const blocks: string[] = [];
  const parts = css.replace(/\/\*[^]*?\*\//g, '').matchAll(/([^{};]*)([{};])/g);
  for (const [, text = '', end] of parts) {
    const name = /^\s*--([\w-]+):/.exec(text)?.[1];
    if (end === '{') blocks.push(text);
    else if (name && !blocks.some((block) => /data-theme|prefers-color-scheme/.test(block)))
      names.add(name);
    if (end === '}') blocks.pop();
  }
  return names;
}

function tokensOf(css: string): Tokens {
  const tokens: Tokens = new Map();
  const everywhere = declaredInEveryTheme(css);
  for (const [name, value] of everyDeclaration(css)) {
    const values = tokens.get(name)?.values ?? new Set();
    tokens.set(name, { values: values.add(value), onlyThemed: !everywhere.has(name) });
  }
  return tokens;
}

const systemColours =
  'AccentColor|AccentColorText|ActiveText|ButtonBorder|ButtonFace|ButtonText|Canvas|CanvasText|Field|FieldText|GrayText|Highlight|HighlightText|LinkText|Mark|MarkText|SelectedItem|SelectedItemText|VisitedText';
const themeColour = new RegExp(
  `light-dark\\(|(?<![\\w-])(?:currentcolor|${systemColours})(?![\\w-])`,
  'i',
);

function reads(value: string, tokens: Tokens) {
  return [...value.matchAll(/(?:var|theme)\(--([\w-]+)\s*(,?)/g)].map(([, name = '', fallback]) => {
    const token = tokens.get(name);
    const values = [...(token?.values ?? [])];
    const differs = values.length > 1 || (fallback !== '' && token?.onlyThemed === true);
    return { values, differs };
  });
}

function followsTheme(value: string, tokens: Tokens): boolean {
  if (themeColour.test(value.replace(/url\([^)]*\)/gi, ''))) return true;
  return reads(value, tokens).some(
    ({ values, differs }) => differs || values.some((one) => followsTheme(one, tokens)),
  );
}

function holdsGradient(value: string, tokens: Tokens): boolean {
  return (
    value.includes('-gradient(') ||
    reads(value, tokens).some(({ values }) => values.some((one) => holdsGradient(one, tokens)))
  );
}

// Whether a token it reads is a whole gradient that differs between the themes.
function readsThemedGradient(value: string, tokens: Tokens): boolean {
  return reads(value, tokens).some(
    ({ values, differs }) =>
      (differs && values.some((one) => holdsGradient(one, tokens))) ||
      values.some((one) => readsThemedGradient(one, tokens)),
  );
}

export function staleGradients(css: string, tokens: Tokens) {
  const stale = [...css.matchAll(declaration)].filter(
    ([text]) =>
      !text.includes('var(--gradient-start)') &&
      (text.includes('-gradient(')
        ? followsTheme(text, tokens)
        : readsThemedGradient(text, tokens)),
  );
  return [...stale, ...css.matchAll(gradientUtility)]
    .map(({ index }) => css.slice(0, index).split('\n').length)
    .sort((one, other) => one - other);
}

const themed = tokensOf(
  '--plain: #000000; --ink: light-dark(#000000, #ffffff); --wash: color-mix(in srgb, var(--ink) 5%, transparent); --shade: linear-gradient(#000000, #111111);',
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
    'Canvas',
    'canvastext',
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

void test('finds a gradient held in a token that differs between the themes, where it is used', () => {
  const tokens = tokensOf(
    "[data-theme='light'] { --sky: linear-gradient(#ffffff, #eeeeee); } [data-theme='dark'] { --sky: linear-gradient(#000000, #111111); } a { --above: var(--sky); }",
  );
  for (const name of ['sky', 'above'])
    assert.deepEqual(staleGradients(`a {\n  background: var(--${name});\n}`, tokens), [2], name);
  const aliased = tokensOf(
    "a { --dawn: linear-gradient(#ffffff, #eeeeee); --dusk: linear-gradient(#000000, #111111); } [data-theme='light'] { --sky: var(--dawn); } [data-theme='dark'] { --sky: var(--dusk); }",
  );
  assert.deepEqual(staleGradients('a {\n  background: var(--sky);\n}', aliased), [2]);
  const once = tokensOf("[data-theme='dark'] { --sky: linear-gradient(#000000, #111111); }");
  assert.deepEqual(staleGradients('a {\n  background: var(--sky, none);\n}', once), [2]);
  const dark = tokensOf(
    '@media (prefers-color-scheme: dark) { :root { --sky: linear-gradient(#000000, #111111); } }',
  );
  assert.deepEqual(staleGradients('a {\n  background: var(--sky, none);\n}', dark), [2]);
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
    e { background: linear-gradient(var(--plain), var(--undeclared, #ffffff)); }
    f { background: linear-gradient(var(--canvas), var(--field-text)); }
    g { background: var(--shade); }
    h { background: linear-gradient(var(--plain, #ffffff), transparent); }
    i { background: url(field.svg), linear-gradient(#000000, transparent); }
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
