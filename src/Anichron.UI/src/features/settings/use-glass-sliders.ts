import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { blurRange, type Glass, opacityRange } from '../../shared/glass';
import { reducesTransparency } from '../../shared/reduced-transparency';

function useGlassPart(part: keyof Glass) {
  const { glass } = useRouter().options.context;
  return {
    value: useSyncExternalStore(glass.subscribe, () => glass.applied()[part]),
    isDisabled: reducesTransparency(),
    onChange: (value: number) => {
      glass.preview(part, value);
    },
    onChangeEnd: (value: number) => {
      void glass.choose(part, value);
    },
    onChangeCancel: () => {
      glass.cancelPreview(part);
    },
  };
}

export function useGlassSliders() {
  const { t } = useTranslation();
  const { glass } = useRouter().options.context;
  return {
    isDisabled: reducesTransparency(),
    reset: () => {
      void glass.reset();
    },
    blur: {
      label: t('settings.glass.blur'),
      ...blurRange(),
      valueLabel: (value: number) => t('settings.glass.blurValue', { value }),
      ...useGlassPart('blur'),
    },
    opacity: {
      label: t('settings.glass.opacity'),
      ...opacityRange(),
      ...useGlassPart('opacity'),
    },
  };
}
