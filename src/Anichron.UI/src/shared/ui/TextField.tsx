import type { ParseKeys } from 'i18next';
import type { Ref } from 'react';
import { useTranslation } from 'react-i18next';
import {
  FieldError,
  Input,
  Label,
  Text,
  TextField as AriaTextField,
  type TextFieldProps as AriaTextFieldProps,
} from 'react-aria-components';
import { usePinned } from './pinned';
import { focusVariant, tv } from './tv';

export const inputStyles = tv({
  base: 'min-h-11 rounded-field border border-border px-3 text-fg field-well',
  variants: {
    isHovered: { true: 'border-fg-muted' },
    ...focusVariant,
    isInvalid: { true: 'border-danger' },
    isDisabled: { true: 'opacity-50' },
  },
});

const fieldStyles = tv({ base: 'flex flex-col gap-1.5' });

export interface TextFieldProps extends Omit<
  AriaTextFieldProps,
  'className' | 'children' | 'isInvalid' | 'validationBehavior' | 'validate'
> {
  label: string;
  description?: string;
  error?: ParseKeys | undefined;
  errorCount?: number | undefined;
  inputRef?: Ref<HTMLInputElement>;
  className?: string;
}

export function TextField({
  label,
  description,
  error,
  errorCount,
  inputRef,
  className,
  ...props
}: TextFieldProps) {
  const { t } = useTranslation();
  const isInvalid = error !== undefined;
  const pin = usePinned('input');
  return (
    <AriaTextField
      {...props}
      isInvalid={isInvalid}
      validationBehavior="aria"
      className={fieldStyles({ class: className })}
    >
      <Label className="text-small font-medium">{label}</Label>
      <Input
        ref={inputRef}
        aria-invalid={isInvalid}
        className={(state) => inputStyles(pin(state))}
      />
      {description && (
        <Text slot="description" className="text-small text-fg-muted">
          {description}
        </Text>
      )}
      <FieldError key={error} className="animate-rise text-small text-danger">
        {error && t(error, { count: errorCount })}
      </FieldError>
    </AriaTextField>
  );
}
