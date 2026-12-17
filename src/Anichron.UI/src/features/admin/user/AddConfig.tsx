import { useTranslation } from 'react-i18next';
import { FormField } from '../../../shared/ui/FormField';
import { FormStatus } from '../../../shared/ui/FormStatus';
import { Modal } from '../../../shared/ui/Modal';
import { useAddConfig } from './use-add-config';

interface AddConfigProps {
  owner: string;
  isOpen: boolean;
  close: () => void;
}

export function AddConfig({ owner, isOpen, close }: AddConfigProps) {
  const { t } = useTranslation();
  const { control, onSubmit, formError, fieldError, retryIn, blocked } = useAddConfig(
    owner,
    isOpen,
    close,
  );
  return (
    <Modal
      isOpen={isOpen}
      title={t('storage.add.title')}
      onClose={close}
      buttons={{
        dismiss: t('cancel'),
        action: {
          label: t('storage.add.submit'),
          onPress: () => void onSubmit(),
          isDisabled: blocked,
        },
      }}
    >
      <form
        aria-label={t('storage.add.title')}
        className="flex flex-col gap-4"
        onSubmit={(event) => void onSubmit(event)}
        noValidate
      >
        <FormStatus error={formError} retryIn={retryIn} />
        <FormField
          control={control}
          name="rootPath"
          label={t('storage.add.path')}
          description={t('storage.add.pathNote')}
          autoComplete="off"
          error={fieldError('rootPath')}
        />
      </form>
    </Modal>
  );
}
