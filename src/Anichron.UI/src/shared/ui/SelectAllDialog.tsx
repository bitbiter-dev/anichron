import { useTranslation } from 'react-i18next';
import type { Selecting } from '../use-selecting';
import { Modal } from './Modal';

interface SelectAllDialogProps {
  selectAll: Selecting['selectAll'];
}

export function SelectAllDialog({ selectAll }: SelectAllDialogProps) {
  const { t } = useTranslation();
  const { asking } = selectAll;
  if (!asking) return null;
  return (
    <Modal
      isOpen={asking.isOpen}
      title={t('select.loadAll.title', { total: asking.total })}
      onClose={selectAll.cancel}
      buttons={{
        dismiss: t('cancel'),
        action: { label: t('select.loadAll.confirm'), onPress: selectAll.confirm },
      }}
    >
      <p>{t('select.loadAll.body', { count: asking.remaining })}</p>
    </Modal>
  );
}
