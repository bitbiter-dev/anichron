import { describe, expect, it } from 'vitest';
import { guidOf, integerOf } from './search';

const id = '0b7f6c1e-3d2a-4f5b-9c8d-7e6f5a4b3c2d';

describe('guidOf', () => {
  it('keeps a guid in either case', () => {
    expect(guidOf(id)).toBe(id);
    expect(guidOf(id.toUpperCase())).toBe(id.toUpperCase());
  });

  it('drops a string that only contains a guid', () => {
    expect(guidOf(`x${id}`)).toBeUndefined();
    expect(guidOf(`${id}x`)).toBeUndefined();
  });

  it('drops a value that is not a string, even one that reads as a guid', () => {
    expect(guidOf([id])).toBeUndefined();
    expect(guidOf(undefined)).toBeUndefined();
  });
});

describe('integerOf', () => {
  it('keeps an integer', () => {
    expect(integerOf(2023)).toBe(2023);
  });

  it('reads anything else as no number', () => {
    expect(integerOf('2023')).toBeNaN();
    expect(integerOf(2023.5)).toBeNaN();
    expect(integerOf(undefined)).toBeNaN();
  });
});
