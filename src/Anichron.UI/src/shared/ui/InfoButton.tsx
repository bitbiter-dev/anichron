import { Info } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button, Dialog, DialogTrigger, OverlayArrow, Popover } from 'react-aria-components';
import { roundButton } from './CloseButton';
import { usePinned } from './pinned';
import { sheetMotion } from './motion-classes';
import { tv } from './tv';

const infoButtonStyles = tv({ extend: roundButton, base: '-m-2.5 shrink-0 text-fg-muted' });

interface InfoButtonProps {
  label: string;
  children: ReactNode;
}

export function InfoButton({ label, children }: InfoButtonProps) {
  const pin = usePinned('info');
  return (
    <DialogTrigger>
      <Button aria-label={label} className={(state) => infoButtonStyles(pin(state))}>
        <Info aria-hidden className="size-5" />
      </Button>
      <Popover
        placement="bottom"
        offset={12}
        className={`w-[min(var(--container-xl),calc(100vw-2rem))] origin-top rounded-card bg-bubble px-4 py-3 text-fg shadow-(--shadow-bubble) ${sheetMotion} data-[placement=top]:origin-bottom`}
      >
        <OverlayArrow className="group">
          <svg
            aria-hidden
            viewBox="0 0 16 8"
            className="block h-2 w-4 fill-bubble group-data-[placement=bottom]:rotate-180"
          >
            <path d="M0 0 L8 8 L16 0 Z" />
          </svg>
        </OverlayArrow>
        <Dialog aria-label={label} className="outline-none">
          {children}
        </Dialog>
      </Popover>
    </DialogTrigger>
  );
}
