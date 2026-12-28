import type { ReactNode } from 'react';
import { Dialog, Heading, Modal as AriaModal, ModalOverlay } from 'react-aria-components';
import { Button } from './Button';
import { CloseButton } from './CloseButton';
import { riseMotion, scrimMotion, sheetMotion } from './motion-classes';
import { tv } from './tv';
import { whileOpen } from '../use-dialog';
import { useSecondTap } from '../use-second-tap';

const modalStyles =
  'w-full max-w-sm rounded-card bg-surface-raised p-6 text-fg shadow-(--shadow-glass)';

const modalLayout = tv({
  slots: {
    overlay: `fixed inset-0 z-40 flex justify-center ${scrimMotion}`,
    panel: modalStyles,
    body: 'flex flex-col outline-none',
    title: 'text-title',
  },
  variants: {
    placement: {
      centre: {
        overlay: 'items-center bg-scrim/50 p-4',
        body: 'gap-4',
        title: 'font-semibold',
      },
      bottom: {
        overlay: 'items-end bg-scrim/25 px-4 pb-(--bottom-bar-bottom) backdrop-blur-sm',
        panel: 'origin-bottom bg-bubble p-5',
        body: 'gap-5',
        title: 'font-bold',
      },
    },
    motion: { sheet: { panel: sheetMotion }, rise: { panel: riseMotion } },
  },
  defaultVariants: { placement: 'centre', motion: 'sheet' },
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

interface ModalLook {
  placement?: 'centre' | 'bottom';
  motion?: 'sheet' | 'rise';
  title: string;
  alert?: boolean;
  locked?: boolean;
  children?: ReactNode;
}

interface HeldModal {
  isOpen: boolean;
  onClose: () => void;
  buttons?: ModalButtons;
}

interface TriggeredModal {
  isOpen?: undefined;
  onClose?: undefined;
  buttons?: undefined;
}

type ModalProps = ModalLook & (HeldModal | TriggeredModal);

export function Modal({
  isOpen,
  placement,
  motion,
  title,
  onClose,
  alert,
  locked,
  buttons,
  children,
}: ModalProps) {
  const layout = modalLayout({ placement, motion });
  const [opened, isOver] = useSecondTap();
  return (
    <ModalOverlay
      isOpen={isOpen}
      isDismissable={!(alert || locked)}
      isKeyboardDismissDisabled={locked}
      shouldCloseOnInteractOutside={isOver}
      onOpenChange={onClose}
      className={layout.overlay()}
    >
      <AriaModal ref={opened} className={layout.panel()}>
        <Dialog role={alert ? 'alertdialog' : 'dialog'} className={layout.body()}>
          {({ close }) => (
            <>
              <ModalHead
                title={title}
                className={layout.title()}
                placement={placement}
                close={close}
              />
              {children}
              {buttons && (
                <ButtonRow {...buttons} alert={alert} isOpen={isOpen} onDismiss={close} />
              )}
            </>
          )}
        </Dialog>
      </AriaModal>
    </ModalOverlay>
  );
}

interface ModalHeadProps {
  title: string;
  className: string;
  placement: ModalProps['placement'];
  close: () => void;
}

function ModalHead({ title, className, placement, close }: ModalHeadProps) {
  const heading = (
    <Heading slot="title" className={className}>
      {title}
    </Heading>
  );
  if (placement !== 'bottom') return heading;
  return (
    <div className="flex items-center justify-between gap-3">
      {heading}
      <CloseButton close={close} />
    </div>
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
          onPress={whileOpen(isOpen, action.onPress)}
        >
          {action.label}
        </Button>
      )}
    </div>
  );
}
