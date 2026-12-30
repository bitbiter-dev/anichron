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
  return { blur: 10, opacity: 0.3 };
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

export function applyGlass({ blur, opacity }: Glass) {
  const { style } = document.documentElement;
  style.setProperty('--glass-blur', `${String(blur)}px`);
  style.setProperty('--glass-opacity', String(opacity));
}

export function createGlassChoice({ session }: { session: Session }, settings: Settings) {
  const unset = glassDefault();
  const changes = createChanges();
  let previewing: Glass | null = null;
  let saving: Glass | null = null;
  const show = (glass: Glass | null) => {
    previewing = glass;
    changes.notify();
  };
  const saved = () => session.user()?.glass ?? null;
  const applied = () => previewing ?? saving ?? saved() ?? unset;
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
    cancelPreview: () => {
      show(null);
    },
    choose: async (glass: Glass | null) => {
      const chosen = glass ?? unset;
      saving = chosen;
      show(null);
      await settings.choose('glass', glass, 'settings.glass.notSaved');
      if (saving !== chosen) return;
      saving = null;
      changes.notify();
    },
    subscribe,
    watch: () =>
      subscribe(() => {
        applyGlass(applied());
      }),
  };
}
