import { ChevronDown } from 'lucide-react';
import { type ReactNode, useId } from 'react';
import { Button, Dialog, DialogTrigger, Popover } from 'react-aria-components';
import { usePointerPick } from '../use-pointer-pick';
import { rowLayout } from './Row';

interface PopoverRowProps {
  label: string;
  value: string;
  children: (picked: () => void) => ReactNode;
}

export function PopoverRow({ label, value, children }: PopoverRowProps) {
  const labelId = useId();
  const valueId = useId();
  const { onPointerDownCapture, picked } = usePointerPick();
  return (
    <DialogTrigger>
      <Button
        aria-labelledby={`${labelId} ${valueId}`}
        className={`${rowLayout} cursor-default gap-3 text-left outline-none focus-visible:focus-ring-row`}
      >
        <span id={labelId} className="flex-1">
          {label}
        </span>
        <span id={valueId} className="font-normal text-fg-muted">
          {value}
        </span>
        <ChevronDown aria-hidden className="size-5 text-fg-muted" />
      </Button>
      <Popover
        placement="bottom end"
        className="w-[min(var(--container-xs),calc(100vw-2rem))] rounded-card bg-bubble p-3 text-fg shadow-(--shadow-bubble)"
      >
        <Dialog
          aria-label={label}
          onPointerDownCapture={onPointerDownCapture}
          className="outline-none"
        >
          {({ close }) => children(picked(close))}
        </Dialog>
      </Popover>
    </DialogTrigger>
  );
}
