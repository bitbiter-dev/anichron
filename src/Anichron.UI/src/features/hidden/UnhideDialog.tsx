import { useTranslation } from 'react-i18next';
import { Modal } from '../../shared/ui/Modal';
import { useHeld } from '../../shared/use-held';
import type { HiddenScreen } from './use-hidden';

interface UnhideDialogProps {
  unhide: HiddenScreen['unhideSeveral'];
}

export function UnhideDialog({ unhide }: UnhideDialogProps) {
  const { isOpen, shown } = useHeld(unhide.asked > 0 ? unhide.asked : undefined);
  return shown !== undefined && <Confirmation unhide={unhide} isOpen={isOpen} count={shown} />;
}

function Confirmation({
  unhide,
  isOpen,
  count,
}: UnhideDialogProps & { isOpen: boolean; count: number }) {
  const { t } = useTranslation();
  return (
    <Modal
      isOpen={isOpen}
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
