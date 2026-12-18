import assert from 'node:assert/strict';
import { globSync, readFileSync } from 'node:fs';
import { test } from 'node:test';

const tokens = 'src/shared/ui/tokens.css';

const literalEasing =
  /(?<![\w-])(ease|ease-in|ease-out|ease-in-out|linear|step-start|step-end)(?![\w-])|\b(cubic-bezier|linear|steps)\(/;

export function literalEasings(css: string) {
  return css
    .split('\n')
    .flatMap((line, index) =>
      literalEasing.test(line) ? [`${String(index + 1)}: ${line.trim()}`] : [],
    );
}

void test('finds a literal easing', () => {
  assert.deepEqual(literalEasings('a {\n  transition: opacity 1s ease-out;\n}'), [
    '2: transition: opacity 1s ease-out;',
  ]);
  assert.deepEqual(literalEasings('a { animation: x 1s cubic-bezier(0, 0, 1, 1); }').length, 1);
  assert.deepEqual(literalEasings('a { animation: x 1s steps(4); }').length, 1);
  assert.deepEqual(literalEasings('a { animation: x 1s linear infinite; }').length, 1);
});

void test('lets a token and a name that only contains a keyword through', () => {
  assert.deepEqual(
    literalEasings('a { animation: fade-ease-out 1s var(--ease-settle); scale: linear-x; }'),
    [],
  );
});

void test('CSS outside tokens.css reads its easing from a token', () => {
  const found = globSync('src/**/*.css')
    .filter((path) => path !== tokens)
    .flatMap((path) => literalEasings(readFileSync(path, 'utf8')).map((hit) => `${path}:${hit}`));
  assert.deepEqual(found, []);
});
