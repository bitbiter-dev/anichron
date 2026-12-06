import { Info } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button, Dialog, DialogTrigger, Popover } from 'react-aria-components';
import { roundButton } from './CloseButton';
import { tv } from './tv';

export const infoButtonStyles = tv({ base: `${roundButton} -m-2.5 shrink-0 text-fg-muted` });

interface InfoButtonProps {
  label: string;
  children: ReactNode;
  className?: string;
}

export function InfoButton({ label, children, className }: InfoButtonProps) {
  return (
    <DialogTrigger>
      <Button aria-label={label} className={infoButtonStyles({ class: className })}>
        <Info aria-hidden className="size-5" />
      </Button>
      <Popover className="max-w-[min(20rem,calc(100vw-2rem))] rounded-field bg-surface-raised p-3 text-small text-fg shadow-(--shadow-glass)">
        <Dialog aria-label={label} className="outline-none">
          {children}
        </Dialog>
      </Popover>
    </DialogTrigger>
  );
}
