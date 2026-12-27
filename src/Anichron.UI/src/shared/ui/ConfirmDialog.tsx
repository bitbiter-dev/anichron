import { useTranslation } from 'react-i18next';
import type { Confirmation } from '../use-confirmation';
import { Modal } from './Modal';

export function ConfirmDialog({ confirmation }: { confirmation: Confirmation | undefined }) {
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
          variant: confirmation.variant,
        },
      }}
    >
      <p>{t(confirmation.body, values)}</p>
    </Modal>
  );
}
