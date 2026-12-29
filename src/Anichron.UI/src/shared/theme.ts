import { createChanges, listen } from './listen';

export function themes() {
  return ['system', 'light', 'dark'] as const;
}
export type Theme = ReturnType<typeof themes>[number];
export type ThemeChoice = ReturnType<typeof createThemeChoice>;

function storageKey() {
  return 'anichron.theme';
}

export function themeColour() {
  return 'meta[name="theme-color"]';
}

export function storedTheme(): Theme {
  try {
    const stored = localStorage.getItem(storageKey());
    return themes().find((theme) => theme === stored) ?? 'system';
  } catch {
    return 'system';
  }
}

function store(theme: Theme) {
  try {
    localStorage.setItem(storageKey(), theme);
  } catch {
    // Storage unavailable.
  }
}

export function applyTheme(theme: Theme) {
  document.querySelector(`${themeColour()}:not([media])`)?.remove();
  if (theme === 'system') {
    document.documentElement.removeAttribute('data-theme');
    return;
  }
  document.documentElement.setAttribute('data-theme', theme);
  for (const scheme of document.querySelectorAll(
    `${themeColour()}[media="(prefers-color-scheme: ${theme})"]`,
  )) {
    const chosen = scheme.cloneNode() as Element;
    chosen.removeAttribute('media');
    const first = document.querySelector(`${themeColour()}:not([data-covers-page])`) as Element;
    first.before(chosen);
  }
}

export function colourBars(cover: HTMLElement | null) {
  const tag = document.createElement('meta');
  tag.name = 'theme-color';
  tag.setAttribute('media', 'all');
  tag.content = getComputedStyle(cover as HTMLElement).backgroundColor;
  tag.toggleAttribute('data-covers-page');
  document.head.prepend(tag);
  return () => {
    tag.remove();
  };
}

export function createThemeChoice() {
  let current = storedTheme();
  const changes = createChanges();
  const change = (theme: Theme) => {
    current = theme;
    applyTheme(theme);
    changes.notify();
  };
  return {
    get: () => current,
    choose: (theme: Theme) => {
      store(theme);
      change(theme);
    },
    subscribe: changes.subscribe,
    watch: () => {
      const follow = () => {
        change(storedTheme());
      };
      follow();
      return listen(window, 'storage', follow);
    },
  };
}
