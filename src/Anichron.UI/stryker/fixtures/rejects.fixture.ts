import { test } from 'vitest';

test('passes but leaves a rejection', () => {
  void Promise.reject(new TypeError('rejected on purpose'));
});
