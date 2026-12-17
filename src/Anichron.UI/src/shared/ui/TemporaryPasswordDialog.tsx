import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useCopy } from '../clipboard';
import { Modal } from './Modal';
import { TextField } from './TextField';

interface TemporaryPasswordDialogProps {
  isOpen: boolean;
  title: string;
  children: ReactNode;
  note: string;
  password: string;
  onDone: () => void;
}

export function TemporaryPasswordDialog({
  isOpen,
  title,
  children,
  note,
  password,
  onDone,
}: TemporaryPasswordDialogProps) {
  const { t } = useTranslation();
  const copy = useCopy(password);
  const action = copy.copy && { label: t(copy.label), onPress: copy.copy };
  return (
    <Modal
      isOpen={isOpen}
      locked
      title={title}
      onClose={onDone}
      buttons={{ dismiss: t('temporaryPassword.done'), ...(action && { action }) }}
    >
      {children}
      <TextField
        label={t('temporaryPassword.label')}
        value={password}
        isReadOnly
        className="[&_input]:text-small"
      />
      <p className="text-small text-fg-muted">
        {t('temporaryPassword.once')} {note}
      </p>
      <p role="status" className="sr-only">
        {copy.announcement && t(copy.announcement)}
      </p>
    </Modal>
  );
}
