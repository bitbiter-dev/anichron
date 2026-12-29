import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { themes } from '../../shared/theme';
import { Band } from '../../shared/ui/Band';
import { Button } from '../../shared/ui/Button';
import { GlassPreview } from '../../shared/ui/GlassPreview';
import { Headline, HubPage } from '../../shared/ui/HubPage';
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
    <HubPage title={t('settings.title')}>
      <Headline decorative>{t(greeting.key, { name: greeting.name })}</Headline>
      <LibraryStacks />
      <Appearance />
      <Glass />
      <div className="mt-auto">
        <InstallHint />
      </div>
    </HubPage>
  );
}

function Appearance() {
  const { t } = useTranslation();
  const { theme } = useRouter().options.context;
  return (
    <Band title={t('settings.appearance')} layout="inset">
      <SegmentedControl
        label={t('settings.theme')}
        options={themes().map((value) => ({ value, label: t(`settings.themes.${value}`) }))}
        value={useSyncExternalStore(theme.subscribe, theme.get)}
        onChange={theme.choose}
        className="px-4 py-3 max-zoomed:px-2"
      />
      <SelectRow {...useLanguageChoice()} />
      <RowLink to="/settings/animations" detail={t(useAnimationsSummary())}>
        {t('settings.animations.title')}
      </RowLink>
    </Band>
  );
}

function Glass() {
  const { t } = useTranslation();
  const { isDisabled, reset, blur, opacity } = useGlassSliders();
  return (
    <Band title={t('settings.glass.title')} layout="form">
      <GlassPreview />
      {isDisabled && <p className="text-small text-fg-muted">{t('settings.glass.reduced')}</p>}
      <Slider {...blur} />
      <Slider {...opacity} />
      <Button
        variant="secondary"
        isDisabled={isDisabled}
        onPress={reset}
        className="text-accent-on-backdrop"
      >
        {t('settings.glass.reset')}
      </Button>
    </Band>
  );
}
