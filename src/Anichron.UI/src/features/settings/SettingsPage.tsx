import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { themes } from '../../shared/theme';
import { PopoverRow } from '../../shared/ui/PopoverRow';
import { RadioList } from '../../shared/ui/RadioList';
import { SegmentedControl } from '../../shared/ui/SegmentedControl';
import { Switch } from '../../shared/ui/Switch';
import { useGreeting } from './greeting';
import { InstallHint } from './InstallHint';
import { LibraryStacks } from './LibraryStacks';
import { useLanguageRadios } from './use-language-radios';
import { useYearTransitionToggle } from './use-year-transition-toggle';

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
      <div className="mt-auto">
        <InstallHint />
      </div>
    </main>
  );
}

function Appearance() {
  const { t } = useTranslation();
  const { theme } = useRouter().options.context;
  const yearTransition = useYearTransitionToggle();
  const { chosen, ...languages } = useLanguageRadios();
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
        <PopoverRow label={languages.label} value={chosen}>
          {(picked) => (
            <RadioList
              {...languages}
              onChange={(value) => {
                languages.onChange(value);
                picked();
              }}
            />
          )}
        </PopoverRow>
        <Switch {...yearTransition}>{t('settings.yearTransition')}</Switch>
      </div>
    </section>
  );
}
