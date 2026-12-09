import { describe, expect, it, vi } from 'vitest';
import { perSchemeThemeColourTags, surfaceColour, themeColourTags } from '../test/index-head';

async function start() {
  await import(`./theme-init?run=${crypto.randomUUID()}`);
}

describe('the theme start-up script', () => {
  it.each(['light', 'dark'] as const)(
    'starts in a stored %s choice, with its surface as the theme colour',
    async (theme) => {
      localStorage.setItem('anichron.theme', theme);

      await start();

      expect(document.documentElement).toHaveAttribute('data-theme', theme);
      expect(themeColourTags()).toEqual([
        `any scheme: ${surfaceColour(theme)}`,
        ...perSchemeThemeColourTags(),
      ]);
    },
  );

  it('follows the device without a stored choice', async () => {
    await start();

    expect(document.documentElement).not.toHaveAttribute('data-theme');
    expect(themeColourTags()).toEqual(perSchemeThemeColourTags());
  });

  it('follows the device when storage is blocked', async () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('blocked', 'SecurityError');
    });

    await start();

    expect(document.documentElement).not.toHaveAttribute('data-theme');
    expect(themeColourTags()).toEqual(perSchemeThemeColourTags());
  });
});
