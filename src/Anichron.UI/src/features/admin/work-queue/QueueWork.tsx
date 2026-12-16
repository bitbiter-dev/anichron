import { useTranslation } from 'react-i18next';
import { Failed } from '../../../shared/ui/Failed';
import { Modal } from '../../../shared/ui/Modal';
import { Select } from '../../../shared/ui/Select';
import type { QueueScreen } from './use-queue';
import { kindLabel } from './view';

export function QueueWork({ queue }: { queue: QueueScreen }) {
  const { t } = useTranslation();
  const { action } = queue;
  return (
    <Modal
      isOpen={queue.open}
      title={t('workItems.queue.title')}
      onClose={queue.close}
      buttons={{
        dismiss: t('cancel'),
        action: { label: t(action.label), onPress: action.run, isDisabled: action.isDisabled },
      }}
    >
      <Select
        label={t('workItems.queue.kind')}
        items={queue.kinds.map((k) => ({ id: k, text: t(kindLabel(k)) }))}
        value={queue.kind}
        onChange={queue.chooseKind}
      />
      <Configs queue={queue} />
      <Notice queue={queue} />
    </Modal>
  );
}

function Configs({ queue }: { queue: QueueScreen }) {
  const { t } = useTranslation();
  if (queue.configsFailure)
    return <Failed message={queue.configsFailure} onRetry={queue.retryConfigs} />;
  return (
    <Select
      label={t('workItems.queue.storageConfig')}
      placeholder={t('workItems.queue.selectConfig')}
      items={queue.configs.map((c) => ({
        id: c.id,
        text: t('workItems.queue.configOption', { owner: c.ownerName, path: c.rootPath }),
      }))}
      value={queue.configId}
      onChange={queue.chooseConfig}
      description={queue.noConfigs ? t('workItems.queue.noConfigs') : undefined}
    />
  );
}

function Notice({ queue }: { queue: QueueScreen }) {
  const { t } = useTranslation();
  return (
    <p role={queue.failed ? 'alert' : 'status'} className="text-small empty:hidden">
      {queue.notice && t(queue.notice)}
    </p>
  );
}
