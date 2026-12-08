import { useRouter } from '@tanstack/react-router';
import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { themes } from '../../shared/theme';
import { Card } from '../../shared/ui/Card';
import { RowLink } from '../../shared/ui/Row';
import { SignOutRow } from '../../shared/ui/SignOut';
import { SegmentedControl } from '../../shared/ui/SegmentedControl';
import { RadioList } from '../../shared/ui/RadioList';
import { Switch } from '../../shared/ui/Switch';
import { useAccount } from './account';
import { InstallRow } from './InstallRow';
import { useLanguageRadios } from './use-language-radios';
import { useYearTransitionToggle } from './use-year-transition-toggle';

const divider = 'border-t border-border';

export function SettingsPage() {
  const { t } = useTranslation();
  const { theme } = useRouter().options.context;
  const account = useAccount();
  const yearTransition = useYearTransitionToggle();
  const languageRadios = useLanguageRadios();
  return (
    <main className="flex flex-col gap-6 p-4">
      <Card as="section" aria-labelledby="settings-account" padded={false}>
        <h2 id="settings-account" className="sr-only">
          {t('settings.account')}
        </h2>
        <Account {...account} />
        <div className={divider}>
          <RowLink to="/settings/password">{t('settings.changePassword')}</RowLink>
        </div>
      </Card>
      <Card as="section" className="gap-3">
        <h2 className="font-semibold">{t('settings.appearance')}</h2>
        <SegmentedControl
          label={t('settings.theme')}
          options={themes().map((value) => ({ value, label: t(`settings.themes.${value}`) }))}
          value={useSyncExternalStore(theme.subscribe, theme.get)}
          onChange={theme.choose}
        />
        <RadioList {...languageRadios} />
        <Switch
          isSelected={yearTransition.enabled}
          isDisabled={!yearTransition.loaded}
          onChange={yearTransition.toggle}
        >
          {t('settings.yearTransition')}
        </Switch>
      </Card>
      <Card as="section" aria-labelledby="settings-library" padded={false}>
        <h2 id="settings-library" className="p-4 font-semibold">
          {t('settings.library')}
        </h2>
        <div className={divider}>
          <RowLink to="/hidden">{t('hidden.title')}</RowLink>
        </div>
        <div className={divider}>
          <RowLink to="/removed">{t('removed.title')}</RowLink>
        </div>
      </Card>
      <InstallRow />
      <Card padded={false}>
        <SignOutRow />
      </Card>
    </main>
  );
}

interface AccountProps {
  name: string;
  initial: string;
}

function Account({ name, initial }: AccountProps) {
  return (
    <div className="flex items-center gap-3 p-4">
      <span
        aria-hidden
        className="flex size-11 items-center justify-center rounded-full bg-accent font-semibold text-on-accent"
      >
        {initial}
      </span>
      <span className="font-semibold">{name}</span>
    </div>
  );
}
