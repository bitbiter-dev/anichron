import {
  fewestGlassBlur,
  fewestGlassOpacity,
  glassBlurStep,
  glassOpacityStep,
  mostGlassBlur,
  mostGlassOpacity,
} from '../api/generated/limits';
import type { Glass } from '../api/profile';
import type { Session } from '../api/session';
import { createChanges } from './listen';
import type { Settings } from './settings';

export type { Glass };

export type GlassChoice = ReturnType<typeof createGlassChoice>;

export function glassDefault(): Glass {
  return { blur: 2, opacity: 0.65 };
}

export function blurRange() {
  return { minValue: fewestGlassBlur, maxValue: mostGlassBlur, step: glassBlurStep };
}

export function opacityRange() {
  return {
    minValue: fewestGlassOpacity,
    maxValue: mostGlassOpacity,
    step: glassOpacityStep,
    formatOptions: { style: 'percent' } as const,
  };
}

function setGlass(name: 'glass' | 'glass-default', { blur, opacity }: Glass) {
  const { style } = document.documentElement;
  style.setProperty(`--${name}-blur`, `${String(blur)}px`);
  style.setProperty(`--${name}-opacity`, String(opacity));
}

export function applyGlassDefault() {
  setGlass('glass-default', glassDefault());
}

export function applyGlass(glass: Glass) {
  setGlass('glass', glass);
}

export function createGlassChoice({ session }: { session: Session }, settings: Settings) {
  const unset = glassDefault();
  const changes = createChanges();
  let previewing: Glass | null = null;
  const show = (glass: Glass | null) => {
    previewing = glass;
    changes.notify();
  };
  const saved = () => session.user()?.glass ?? null;
  const applied = () => previewing ?? saved() ?? unset;
  const subscribe = (listener: () => void) => {
    const stops = [changes.subscribe(listener), session.onChange(listener)];
    return () => {
      for (const stop of stops) stop();
    };
  };
  return {
    saved,
    applied,
    preview: (glass: Glass) => {
      show(glass);
    },
    choose: async (glass: Glass | null) => {
      const chosen = glass ?? unset;
      show(chosen);
      await settings.choose('glass', glass, 'settings.glass.notSaved');
      if (previewing === chosen) show(null);
    },
    subscribe,
    watch: () =>
      subscribe(() => {
        applyGlass(applied());
      }),
  };
}
