import type { ReactNode } from 'react';
import { Dialog, Heading, Modal as AriaModal, ModalOverlay } from 'react-aria-components';
import { Button } from './Button';

export const modalStyles =
  'w-full max-w-sm rounded-card bg-surface-raised p-6 text-fg shadow-(--shadow-glass)';

interface ModalAction {
  label: string;
  onPress: () => void;
  variant?: 'primary' | 'danger';
  isDisabled?: boolean;
}

interface ModalButtons {
  dismiss: string;
  action?: ModalAction;
}

interface ModalProps {
  title: string;
  onClose: () => void;
  alert?: boolean;
  locked?: boolean;
  buttons?: ModalButtons;
  children?: ReactNode;
}

export function Modal({ title, onClose, alert, locked, buttons, children }: ModalProps) {
  return (
    <ModalOverlay
      isOpen
      isDismissable={!(alert || locked)}
      isKeyboardDismissDisabled={locked}
      onOpenChange={onClose}
      className="fixed inset-0 z-40 flex items-center justify-center bg-scrim/50 p-4"
    >
      <AriaModal className={modalStyles}>
        <Dialog
          role={alert ? 'alertdialog' : 'dialog'}
          className="flex flex-col gap-4 outline-none"
        >
          <Heading slot="title" className="text-title font-semibold">
            {title}
          </Heading>
          {children}
          {buttons && <ButtonRow {...buttons} alert={alert} onDismiss={onClose} />}
        </Dialog>
      </AriaModal>
    </ModalOverlay>
  );
}

interface ButtonRowProps extends ModalButtons {
  alert: boolean | undefined;
  onDismiss: () => void;
}

function ButtonRow({ dismiss, action, alert, onDismiss }: ButtonRowProps) {
  return (
    <div className="flex justify-end gap-2">
      <Button autoFocus={alert} variant="secondary" onPress={onDismiss}>
        {dismiss}
      </Button>
      {action && (
        <Button variant={action.variant} isDisabled={action.isDisabled} onPress={action.onPress}>
          {action.label}
        </Button>
      )}
    </div>
  );
}
