import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { StorageConfig } from '../../api/storage-configs';
import type { QueueableWorkKind } from '../../api/work-items';
import { Button } from '../../shared/ui/Button';
import { Modal } from '../../shared/ui/Modal';

const queueableKinds: QueueableWorkKind[] = ['Crawl', 'BurstDetection', 'CompactPreview'];

interface QueueWorkProps {
  configs: StorageConfig[];
  noConfigs: boolean;
  onClose: () => void;
  onEnqueue: (kind: QueueableWorkKind, storageConfigId: string) => void;
  isPending: boolean;
  failed: boolean;
}

export function QueueWork({
  configs,
  noConfigs,
  onClose,
  onEnqueue,
  isPending,
  failed,
}: QueueWorkProps) {
  const { t } = useTranslation();
  const [kind, setKind] = useState<QueueableWorkKind>('Crawl');
  const [configId, setConfigId] = useState('');
  return (
    <Modal title={t('workItems.queue.title')} onClose={onClose}>
      <div className="flex flex-col gap-4">
        <label className="flex flex-col gap-1.5">
          <span className="text-small font-medium">{t('workItems.queue.kind')}</span>
          <select
            value={kind}
            onChange={(e) => {
              setKind(e.target.value as QueueableWorkKind);
            }}
            className="min-h-11 rounded-field border border-border bg-surface px-3 text-fg"
          >
            {queueableKinds.map((k) => (
              <option key={k} value={k}>
                {t(`workItems.kinds.${k}`)}
              </option>
            ))}
          </select>
        </label>
        <label className="flex flex-col gap-1.5">
          <span className="text-small font-medium">{t('workItems.queue.storageConfig')}</span>
          <select
            value={configId}
            onChange={(e) => {
              setConfigId(e.target.value);
            }}
            className="min-h-11 rounded-field border border-border bg-surface px-3 text-fg"
          >
            <option value="" disabled>
              {t('workItems.queue.selectConfig')}
            </option>
            {configs.map((c) => (
              <option key={c.id} value={c.id}>
                {t('workItems.queue.configOption', { owner: c.ownerName, path: c.rootPath })}
              </option>
            ))}
          </select>
          {noConfigs && (
            <p className="text-small text-fg-muted">{t('workItems.queue.noConfigs')}</p>
          )}
        </label>
        {failed && <p role="alert">{t('workItems.queue.failed')}</p>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onPress={onClose}>
            {t('workItems.queue.cancel')}
          </Button>
          <Button
            isDisabled={isPending || !configId}
            onPress={() => {
              onEnqueue(kind, configId);
            }}
          >
            {t(`workItems.queue.submit.${kind}`)}
          </Button>
        </div>
      </div>
    </Modal>
  );
}
