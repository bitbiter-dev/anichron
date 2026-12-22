import type { ParseKeys } from 'i18next';
import { Check, ChevronDown } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import {
  Button,
  FieldError,
  Label,
  ListBox,
  ListBoxItem,
  type ListBoxProps,
  Popover,
  Select as AriaSelect,
  SelectValue,
  Text,
} from 'react-aria-components';
import { usePinned } from './pinned';
import { inputStyles } from './TextField';
import { tv } from './tv';
import { sheetMotion } from './motion-classes';

const selectTriggerStyles = tv({
  extend: inputStyles,
  base: 'flex w-full items-center justify-between gap-2 text-start',
});

const optionStyles = tv({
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
  const pin = usePinned('select-trigger');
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
      <Button className={(state) => selectTriggerStyles({ ...pin(state), isInvalid })}>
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
        className={`w-(--trigger-width) origin-top ${sheetMotion} data-[placement=top]:origin-bottom`}
      >
        <SelectPanel items={items} />
      </Popover>
    </AriaSelect>
  );
}

type SelectPanelProps = Omit<ListBoxProps<SelectItem>, 'items' | 'children' | 'className'> & {
  items: readonly SelectItem[];
};

export function SelectPanel(props: SelectPanelProps) {
  return (
    <div className="rounded-field bg-surface-raised p-1 text-fg shadow-(--shadow-glass)">
      <ListBox {...props} className="max-h-72 overflow-auto outline-none">
        {(item) => <Option item={item} />}
      </ListBox>
    </div>
  );
}

function Option({ item }: { item: SelectItem }) {
  const pin = usePinned('option', item.id);
  return (
    <ListBoxItem id={item.id} textValue={item.text} className={(state) => optionStyles(pin(state))}>
      {({ isSelected }) => (
        <>
          {item.text}
          {isSelected && <Check aria-hidden className="size-4 shrink-0 animate-pop" />}
        </>
      )}
    </ListBoxItem>
  );
}
