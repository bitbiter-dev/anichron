import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Modal } from '../../shared/ui/Modal';
import { focusVariant, tv } from '../../shared/ui/tv';
import { type ShownStep, useInstallHint } from './install-hint';

const hintStyles = tv({
  base: 'mx-auto flex min-h-11 items-center rounded-full px-3 text-center text-accent-on-backdrop',
  variants: focusVariant,
});

export function InstallHint() {
  const { t } = useTranslation();
  const hint = useInstallHint();
  if (!hint) return null;
  return (
    <>
      <Button onPress={hint.press} className={(state) => hintStyles(state)}>
        {t('settings.install.hint')}
      </Button>
      <HowToInstall isOpen={hint.open} steps={hint.steps} close={hint.close} />
    </>
  );
}
interface HowToInstallProps {
  isOpen: boolean;
  steps: readonly ShownStep[] | undefined;
  close: () => void;
}

function HowToInstall({ isOpen, steps, close }: HowToInstallProps) {
  const { t } = useTranslation();
  return (
    <Modal
      isOpen={isOpen}
      title={t('settings.install.title')}
      onClose={close}
      buttons={{ dismiss: t('settings.install.close') }}
    >
      {steps ? <Steps steps={steps} /> : <p>{t('settings.install.steps.android')}</p>}
    </Modal>
  );
}

function Steps({ steps }: { steps: readonly ShownStep[] }) {
  const { t } = useTranslation();
  return (
    <ol className="flex flex-col gap-3">
      {steps.map(({ step, icon: Icon, shape }) => (
        <li key={step} className="flex items-center gap-3">
          <span
            aria-hidden
            className={`flex shrink-0 items-center bg-surface text-accent ${shapes[shape]}`}
          >
            <Icon aria-hidden className="size-5" />
          </span>
          {t(`settings.install.ios.${step}`)}
        </li>
      ))}
    </ol>
  );
}

const shapes = {
  button: 'size-11 justify-center rounded-full',
  row: 'h-11 w-24 justify-end rounded-field px-3',
} as const;
