import { useTranslation } from 'react-i18next';
import { Modal } from '../../shared/ui/Modal';
import type { HiddenScreen } from './use-hidden';

interface UnhideDialogProps {
  unhide: HiddenScreen['unhideSeveral'];
}

export function UnhideDialog({ unhide }: UnhideDialogProps) {
  return unhide.asked > 0 && <Confirmation unhide={unhide} />;
}

function Confirmation({ unhide }: UnhideDialogProps) {
  const { t } = useTranslation();
  const count = unhide.asked;
  return (
    <Modal
      isOpen={unhide.isOpen}
      title={t('hidden.confirm.title', { count })}
      onClose={unhide.cancel}
      buttons={{
        dismiss: t('cancel'),
        action: { label: t('hidden.unhide'), onPress: unhide.confirm },
      }}
    >
      <p>{t('hidden.confirm.body', { count })}</p>
    </Modal>
  );
}
