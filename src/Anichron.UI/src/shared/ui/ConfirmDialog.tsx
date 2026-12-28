import { useTranslation } from 'react-i18next';
import type { Confirmation } from '../use-confirmation';
import { Modal } from './Modal';

interface ConfirmDialogProps {
  confirmation: Confirmation | undefined;
  variant?: 'primary' | 'danger';
}

export function ConfirmDialog({ confirmation, variant = 'danger' }: ConfirmDialogProps) {
  const { t } = useTranslation();
  if (!confirmation) return null;
  const { values } = confirmation;
  return (
    <Modal
      isOpen={confirmation.isOpen}
      alert={confirmation.alert}
      title={t(confirmation.title, values)}
      onClose={confirmation.cancel}
      buttons={{
        dismiss: t('cancel'),
        action: {
          label: t(confirmation.action, values),
          onPress: confirmation.confirm,
          variant,
        },
      }}
    >
      <p>{t(confirmation.body, values)}</p>
    </Modal>
  );
}
