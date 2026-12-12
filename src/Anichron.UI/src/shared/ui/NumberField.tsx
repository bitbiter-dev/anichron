import { Minus, Plus } from 'lucide-react';
import { Button, Group, Input, Label, NumberField as AriaNumberField } from 'react-aria-components';
import { inputStyles } from './TextField';
import { focusVariant, tv } from './tv';

export const stepStyles = tv({
  base: 'flex size-11 items-center justify-center rounded-full text-accent',
  variants: {
    isHovered: { true: 'bg-surface' },
    isPressed: { true: 'bg-surface' },
    ...focusVariant,
    isDisabled: { true: 'text-fg-muted opacity-50' },
  },
});

interface NumberFieldProps {
  label: string;
  value: number;
  minValue: number;
  maxValue: number;
  onChange: (value: number) => void;
}

export function NumberField({ label, ...props }: NumberFieldProps) {
  return (
    <AriaNumberField {...props} className="flex flex-col items-center gap-1.5">
      <Label className="text-small font-medium">{label}</Label>
      <Group className="flex flex-col items-center gap-1">
        <Button slot="increment" className={(state) => stepStyles(state)}>
          <Plus aria-hidden className="size-5" />
        </Button>
        <Input className={(state) => inputStyles({ ...state, class: 'w-20 text-center' })} />
        <Button slot="decrement" className={(state) => stepStyles(state)}>
          <Minus aria-hidden className="size-5" />
        </Button>
      </Group>
    </AriaNumberField>
  );
}
