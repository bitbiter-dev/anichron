import { useTranslation } from 'react-i18next';
import { Modal } from '../../shared/ui/Modal';
import type { RemovedScreen } from './use-removed';

interface ForgetDialogProps {
  forget: RemovedScreen['forget'];
}

export function ForgetDialog({ forget }: ForgetDialogProps) {
  return forget.asked > 0 && <Confirmation forget={forget} />;
}

function Confirmation({ forget }: ForgetDialogProps) {
  const { t } = useTranslation();
  const count = forget.asked;
  return (
    <Modal
      alert
      title={t('removed.confirm.title', { count })}
      onClose={forget.cancel}
      buttons={{
        dismiss: t('removed.cancel'),
        action: { label: t('removed.forget'), onPress: forget.confirm, variant: 'danger' },
      }}
    >
      <p>{t('removed.confirm.body', { count })}</p>
    </Modal>
  );
}
