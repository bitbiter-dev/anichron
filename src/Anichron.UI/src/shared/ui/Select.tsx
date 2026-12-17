import type { ParseKeys } from 'i18next';
import { Check, ChevronDown } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import {
  Button,
  FieldError,
  Label,
  ListBox,
  ListBoxItem,
  Popover,
  Select as AriaSelect,
  SelectValue,
  Text,
} from 'react-aria-components';
import { inputStyles } from './TextField';
import { tv } from './tv';
import { sheetMotion } from './motion-classes';

export const selectTriggerStyles = tv({
  extend: inputStyles,
  base: 'flex w-full items-center justify-between gap-2 text-start',
});

export const optionStyles = tv({
  base: 'flex min-h-11 cursor-default items-center justify-between gap-2 rounded-field px-3 outline-none',
  variants: {
    isFocused: { true: 'bg-surface' },
    isSelected: { true: 'font-semibold text-accent' },
  },
});

export interface SelectItem {
  id: string;
  text: string;
}

interface SelectProps {
  label: string;
  items: readonly SelectItem[];
  value: string | null;
  onChange: (value: string) => void;
  placeholder?: string;
  description?: string | undefined;
  error?: ParseKeys | undefined;
  isDisabled?: boolean;
}

export function Select({ label, items, onChange, description, error, ...props }: SelectProps) {
  const { t } = useTranslation();
  const isInvalid = error !== undefined;
  return (
    <AriaSelect
      {...props}
      isInvalid={isInvalid}
      validationBehavior="aria"
      onChange={(key) => {
        if (key !== null) onChange(String(key));
      }}
      className="flex flex-col gap-1.5"
    >
      <Label className="text-small font-medium">{label}</Label>
      <Button className={(state) => selectTriggerStyles({ ...state, isInvalid })}>
        <SelectValue className="truncate data-placeholder:text-fg-muted" />
        <ChevronDown aria-hidden className="size-4 shrink-0 text-fg-muted" />
      </Button>
      {description && (
        <Text slot="description" className="text-small text-fg-muted">
          {description}
        </Text>
      )}
      <FieldError key={error} className="animate-rise text-small text-danger">
        {error && t(error)}
      </FieldError>
      <Popover
        className={`w-(--trigger-width) origin-top rounded-field bg-surface-raised p-1 text-fg shadow-(--shadow-glass) ${sheetMotion} data-[placement=top]:origin-bottom`}
      >
        <ListBox items={items} className="max-h-72 overflow-auto outline-none">
          {(item) => (
            <ListBoxItem
              id={item.id}
              textValue={item.text}
              className={(state) => optionStyles(state)}
            >
              {({ isSelected }) => (
                <>
                  {item.text}
                  {isSelected && <Check aria-hidden className="size-4 shrink-0 animate-pop" />}
                </>
              )}
            </ListBoxItem>
          )}
        </ListBox>
      </Popover>
    </AriaSelect>
  );
}
