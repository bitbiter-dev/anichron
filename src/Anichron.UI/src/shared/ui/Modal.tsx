import type { ReactNode } from 'react';
import { Dialog, Heading, Modal as AriaModal, ModalOverlay } from 'react-aria-components';
import { Button } from './Button';
import { pressWhileOpen } from './modal-action';
import { riseMotion, scrimMotion, sheetMotion } from './motion-classes';
import { tv } from './tv';

export const modalStyles =
  'w-full max-w-sm rounded-card bg-surface-raised p-6 text-fg shadow-(--shadow-glass)';

const panelStyles = tv({
  base: modalStyles,
  variants: { motion: { sheet: sheetMotion, rise: riseMotion } },
  defaultVariants: { motion: 'sheet' },
});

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
  isOpen: boolean;
  motion?: 'sheet' | 'rise';
  title: string;
  onClose: () => void;
  alert?: boolean;
  locked?: boolean;
  buttons?: ModalButtons;
  children?: ReactNode;
}

export function Modal({
  isOpen,
  motion,
  title,
  onClose,
  alert,
  locked,
  buttons,
  children,
}: ModalProps) {
  return (
    <ModalOverlay
      isOpen={isOpen}
      isDismissable={!(alert || locked)}
      isKeyboardDismissDisabled={locked}
      onOpenChange={onClose}
      className={`fixed inset-0 z-40 flex items-center justify-center bg-scrim/50 p-4 ${scrimMotion}`}
    >
      <AriaModal className={panelStyles({ motion })}>
        <Dialog
          role={alert ? 'alertdialog' : 'dialog'}
          className="flex flex-col gap-4 outline-none"
        >
          <Heading slot="title" className="text-title font-semibold">
            {title}
          </Heading>
          {children}
          {buttons && <ButtonRow {...buttons} alert={alert} isOpen={isOpen} onDismiss={onClose} />}
        </Dialog>
      </AriaModal>
    </ModalOverlay>
  );
}

interface ButtonRowProps extends ModalButtons {
  alert: boolean | undefined;
  isOpen: boolean;
  onDismiss: () => void;
}

function ButtonRow({ dismiss, action, alert, isOpen, onDismiss }: ButtonRowProps) {
  return (
    <div className="flex justify-end gap-2">
      <Button autoFocus={alert} variant="secondary" onPress={onDismiss}>
        {dismiss}
      </Button>
      {action && (
        <Button
          variant={action.variant}
          isDisabled={action.isDisabled}
          onPress={pressWhileOpen(isOpen, action.onPress)}
        >
          {action.label}
        </Button>
      )}
    </div>
  );
}
