import { describe, expect, it } from 'vitest';
import { loadGerman } from './languages';

describe('German', () => {
  it('loads on demand', async () => {
    const de = await loadGerman();

    expect(de.settings.language).toBe('Sprache');
  });
});
