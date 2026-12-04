import { useTranslation } from 'react-i18next';
import { Button } from '../../shared/ui/Button';
import { Modal } from '../../shared/ui/Modal';
import type { QueueScreen } from './use-queue';

const selectClass = 'min-h-11 rounded-field border border-border bg-surface px-3 text-fg';

export function QueueWork({ queue }: { queue: QueueScreen }) {
  const { t } = useTranslation();
  return (
    <Modal title={t('workItems.queue.title')} onClose={queue.close}>
      <div className="flex flex-col gap-4">
        <label className="flex flex-col gap-1.5">
          <span className="text-small font-medium">{t('workItems.queue.kind')}</span>
          <select
            value={queue.kind}
            onChange={(e) => {
              queue.chooseKind(e.target.value);
            }}
            className={selectClass}
          >
            {queue.kinds.map((k) => (
              <option key={k} value={k}>
                {t(`workItems.kinds.${k}`)}
              </option>
            ))}
          </select>
        </label>
        <ConfigPicker queue={queue} />
        {queue.unserved && <p className="text-small">{t('workItems.queue.unserved')}</p>}
        <Notice queue={queue} />
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onPress={queue.close}>
            {t('workItems.queue.cancel')}
          </Button>
          <Confirm queue={queue} />
        </div>
      </div>
    </Modal>
  );
}

function ConfigPicker({ queue }: { queue: QueueScreen }) {
  const { t } = useTranslation();
  return (
    <label className="flex flex-col gap-1.5">
      <span className="text-small font-medium">{t('workItems.queue.storageConfig')}</span>
      <select
        value={queue.configId}
        onChange={(e) => {
          queue.chooseConfig(e.target.value);
        }}
        className={selectClass}
      >
        <option value="" disabled>
          {t('workItems.queue.selectConfig')}
        </option>
        {queue.configs.map((c) => (
          <option key={c.id} value={c.id}>
            {t('workItems.queue.configOption', { owner: c.ownerName, path: c.rootPath })}
          </option>
        ))}
      </select>
      {queue.noConfigs && (
        <p className="text-small text-fg-muted">{t('workItems.queue.noConfigs')}</p>
      )}
    </label>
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

function Confirm({ queue }: { queue: QueueScreen }) {
  const { t } = useTranslation();
  const { coalesced } = queue;
  if (coalesced)
    return (
      <Button
        onPress={() => {
          queue.show(coalesced.id);
        }}
      >
        {t('workItems.queue.show')}
      </Button>
    );
  return (
    <Button isDisabled={!queue.canQueue} onPress={queue.queue}>
      {t(queue.confirm)}
    </Button>
  );
}
