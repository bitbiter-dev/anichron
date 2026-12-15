import { Label, RadioButton, RadioField, RadioGroup } from 'react-aria-components';
import { TickMark } from './TickMark';
import { focusVariantOf, tv } from './tv';

export const radioRowStyles = tv({
  base: 'flex min-h-11 cursor-default items-center justify-between gap-3 px-4 transition-colors data-focus-visible:transition-none',
  variants: {
    isHovered: { true: 'bg-surface' },
    isSelected: { true: 'font-semibold' },
    ...focusVariantOf('focus-ring-field-row'),
  },
});

export const radioListStyles =
  'flex flex-col divide-y divide-border overflow-hidden rounded-field border border-border';

interface Option<T extends string> {
  value: T;
  label: string;
}

interface RadioListProps<T extends string> {
  label: string;
  options: readonly Option<T>[];
  value: T;
  onChange: (value: T) => void;
}

export function RadioList<T extends string>({
  label,
  options,
  value,
  onChange,
}: RadioListProps<T>) {
  return (
    <RadioGroup
      value={value}
      onChange={(chosen) => {
        onChange(chosen as T);
      }}
      className="flex flex-col gap-1.5"
    >
      <Label className="text-small font-medium">{label}</Label>
      <div className={radioListStyles}>
        {options.map((option) => (
          <RadioField key={option.value} value={option.value}>
            <RadioButton className={(state) => radioRowStyles(state)}>
              {({ isSelected }) => (
                <>
                  {option.label}
                  <TickMark selected={isSelected} afterShrink />
                </>
              )}
            </RadioButton>
          </RadioField>
        ))}
      </div>
    </RadioGroup>
  );
}
