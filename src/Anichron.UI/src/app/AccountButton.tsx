import { UserRound } from 'lucide-react';
import { Button, DialogTrigger } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { useSignOut } from '../shared/use-sign-out';
import { Modal } from '../shared/ui/Modal';
import { barIcon } from '../shared/ui/Pill';
import { pillActionStyles } from '../shared/ui/PillAction';
import { slotButton } from '../shared/ui/ReturnButton';
import { RouterLink } from '../shared/ui/RouterLink';

export function AccountButton({ show }: { show: () => void }) {
  const { t } = useTranslation();
  return (
    <DialogTrigger>
      <Button aria-label={t('settings.account')} onFocus={show} className={slotButton()}>
        <UserRound aria-hidden className={barIcon} />
      </Button>
      <AccountDialog />
    </DialogTrigger>
  );
}

function AccountDialog() {
  const { t } = useTranslation();
  const signOut = useSignOut();
  return (
    <Modal placement="bottom" title={t('settings.account')}>
      <div className="flex flex-col gap-2">
        <RouterLink to="/settings/password" className={pillActionStyles({ on: 'bubble' })}>
          {t('settings.changePassword')}
        </RouterLink>
        <Button onPress={signOut} className={pillActionStyles({ tone: 'danger', on: 'bubble' })}>
          {t('signOut')}
        </Button>
      </div>
    </Modal>
  );
}
