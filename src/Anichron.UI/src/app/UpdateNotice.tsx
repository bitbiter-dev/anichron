import { useTranslation } from 'react-i18next';
import { Modal } from '../shared/ui/Modal';
import { useUpdateNotice } from './update-notice';

export function UpdateNotice() {
  const { t } = useTranslation();
  const notice = useUpdateNotice();
  if (!notice) return null;
  return (
    <Modal
      title={t('shell.newVersion')}
      onClose={notice.later}
      buttons={{
        dismiss: t('shell.later'),
        action: { label: t('shell.reload'), onPress: notice.reload },
      }}
    />
  );
}
