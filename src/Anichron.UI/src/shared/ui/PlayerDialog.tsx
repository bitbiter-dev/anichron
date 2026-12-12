import type { ReactNode } from 'react';
import { Dialog, Modal, ModalOverlay } from 'react-aria-components';
import { tv } from './tv';

const overlayStyles = tv({
  base: 'fixed inset-0',
  variants: { layer: { story: 'z-20', frames: 'z-[25]', browsing: 'z-[25]' } },
});

interface PlayerDialogProps {
  label: string;
  layer: 'story' | 'frames' | 'browsing';
  close: () => void;
  children: ReactNode;
}

export function PlayerDialog({ label, layer, close, children }: PlayerDialogProps) {
  return (
    <ModalOverlay isOpen onOpenChange={close} className={overlayStyles({ layer })}>
      <Modal className="size-full">
        <Dialog
          aria-label={label}
          className="relative size-full text-on-player outline-none player-focus"
        >
          {children}
        </Dialog>
      </Modal>
    </ModalOverlay>
  );
}
