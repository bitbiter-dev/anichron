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
  const previews = new Map<keyof Glass, number>();
  let saving: Glass | null = null;
  const saved = () => session.user()?.glass ?? null;
  const chosen = () => saving ?? saved() ?? unset;
  const applied = (): Glass => ({ ...chosen(), ...Object.fromEntries(previews) });
  const subscribe = (listener: () => void) => {
    const stops = [changes.subscribe(listener), session.onChange(listener)];
    return () => {
      for (const stop of stops) stop();
    };
  };
  const choose = async (glass: Glass | null) => {
    const choice = glass ?? unset;
    saving = choice;
    changes.notify();
    await settings.choose('glass', glass, 'settings.glass.notSaved');
    if (saving !== choice) return;
    saving = null;
    changes.notify();
  };
  return {
    applied,
    preview: (part: keyof Glass, value: number) => {
      previews.set(part, value);
      changes.notify();
    },
    cancelPreview: (part: keyof Glass) => {
      previews.delete(part);
      changes.notify();
    },
    choose: (part: keyof Glass, value: number) => {
      previews.delete(part);
      return choose({ ...chosen(), [part]: value });
    },
    reset: () => {
      previews.clear();
      return choose(null);
    },
    subscribe,
    watch: () =>
      subscribe(() => {
        applyGlass(applied());
      }),
  };
}
