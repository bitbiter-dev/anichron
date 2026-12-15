import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { themes } from '../../shared/theme';
import { Button } from '../../shared/ui/Button';
import { GlassPreview } from '../../shared/ui/GlassPreview';
import { SegmentedControl } from '../../shared/ui/SegmentedControl';
import { SelectRow } from '../../shared/ui/SelectRow';
import { Slider } from '../../shared/ui/Slider';
import { RowLink } from '../../shared/ui/Row';
import { useGreeting } from './greeting';
import { InstallHint } from './InstallHint';
import { LibraryStacks } from './LibraryStacks';
import { useGlassSliders } from './use-glass-sliders';
import { useLanguageChoice } from './use-language-choice';
import { useAnimationsSummary } from './use-animation-switches';

export function SettingsPage() {
  const { t } = useTranslation();
  const greeting = useGreeting();
  return (
    <main className="flex min-h-[calc(100dvh-6rem)] flex-col gap-8 px-4 pt-[calc(env(safe-area-inset-top)+3.5rem)]">
      <div aria-hidden className="fixed inset-0 -z-10 settings-backdrop" />
      <h1 className="sr-only">{t('settings.title')}</h1>
      <p aria-hidden className="text-headline font-bold tracking-tight wrap-anywhere">
        {t(greeting.key, { name: greeting.name })}
      </p>
      <LibraryStacks />
      <Appearance />
      <Glass />
      <div className="mt-auto">
        <InstallHint />
      </div>
    </main>
  );
}

function Appearance() {
  const { t } = useTranslation();
  const { theme } = useRouter().options.context;
  return (
    <section aria-labelledby="settings-appearance" className="flex flex-col gap-2">
      <h2 id="settings-appearance" className="px-4 text-small font-semibold text-fg-muted">
        {t('settings.appearance')}
      </h2>
      <div className="-mx-4 flex flex-col px-4 py-1 glass-band">
        <SegmentedControl
          label={t('settings.theme')}
          options={themes().map((value) => ({ value, label: t(`settings.themes.${value}`) }))}
          value={useSyncExternalStore(theme.subscribe, theme.get)}
          onChange={theme.choose}
          className="px-4 py-3"
        />
        <SelectRow {...useLanguageChoice()} />
        <RowLink to="/settings/animations" detail={t(useAnimationsSummary())}>
          {t('settings.animations.title')}
        </RowLink>
      </div>
    </section>
  );
}

function Glass() {
  const { t } = useTranslation();
  const { isDisabled, reset, blur, opacity } = useGlassSliders();
  return (
    <section aria-labelledby="settings-glass" className="flex flex-col gap-2">
      <h2 id="settings-glass" className="px-4 text-small font-semibold text-fg-muted">
        {t('settings.glass.title')}
      </h2>
      <div className="-mx-4 flex flex-col gap-3 px-8 py-4 glass-band">
        <GlassPreview />
        {isDisabled && <p className="text-small text-fg-muted">{t('settings.glass.reduced')}</p>}
        <Slider {...blur} />
        <Slider {...opacity} />
        <Button variant="secondary" isDisabled={isDisabled} onPress={reset}>
          {t('settings.glass.reset')}
        </Button>
      </div>
    </section>
  );
}
