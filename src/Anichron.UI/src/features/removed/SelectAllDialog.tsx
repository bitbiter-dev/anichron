import { useTranslation } from 'react-i18next';
import { Modal } from '../../shared/ui/Modal';
import type { RemovedScreen } from './use-removed';

interface SelectAllDialogProps {
  selectAll: RemovedScreen['selectAll'];
}

export function SelectAllDialog({ selectAll }: SelectAllDialogProps) {
  const { t } = useTranslation();
  const { asking } = selectAll;
  if (!asking) return null;
  return (
    <Modal
      title={t('removed.loadAll.title', { total: asking.total })}
      onClose={selectAll.cancel}
      buttons={{
        dismiss: t('removed.cancel'),
        action: { label: t('removed.loadAll.confirm'), onPress: selectAll.confirm },
      }}
    >
      <p>{t('removed.loadAll.body', { count: asking.remaining })}</p>
    </Modal>
  );
}
