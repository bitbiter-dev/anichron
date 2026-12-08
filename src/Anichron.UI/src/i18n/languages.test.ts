import { describe, expect, it } from 'vitest';
import { loaders } from './languages';

describe('German', () => {
  it('loads on demand', async () => {
    const de = await loaders().de();

    expect(de.settings.language).toBe('Sprache');
  });
});
