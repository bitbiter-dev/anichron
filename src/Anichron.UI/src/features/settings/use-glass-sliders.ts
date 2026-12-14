import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import {
  fewestGlassBlur,
  fewestGlassOpacity,
  glassBlurStep,
  glassOpacityStep,
  mostGlassBlur,
  mostGlassOpacity,
} from '../../api/generated/limits';
import { reducesTransparency } from '../../shared/reduced-transparency';

export function useGlassSliders() {
  const { t, i18n } = useTranslation();
  const { glass } = useRouter().options.context;
  const applied = useSyncExternalStore(glass.subscribe, glass.applied);
  const isDisabled = reducesTransparency();
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent' });
  return {
    isDisabled,
    reset: () => {
      void glass.choose(null);
    },
    blur: {
      label: t('settings.glass.blur'),
      value: applied.blur,
      minValue: fewestGlassBlur,
      maxValue: mostGlassBlur,
      step: glassBlurStep,
      valueLabel: (value: number) => t('settings.glass.blurValue', { value }),
      isDisabled,
      onChange: (blur: number) => {
        glass.preview({ ...glass.applied(), blur });
      },
      onChangeEnd: (blur: number) => {
        void glass.choose({ ...glass.applied(), blur });
      },
    },
    opacity: {
      label: t('settings.glass.opacity'),
      value: applied.opacity,
      minValue: fewestGlassOpacity,
      maxValue: mostGlassOpacity,
      step: glassOpacityStep,
      formatOptions: { style: 'percent' } as const,
      valueLabel: (value: number) => percent.format(value),
      isDisabled,
      onChange: (opacity: number) => {
        glass.preview({ ...glass.applied(), opacity });
      },
      onChangeEnd: (opacity: number) => {
        void glass.choose({ ...glass.applied(), opacity });
      },
    },
  };
}
