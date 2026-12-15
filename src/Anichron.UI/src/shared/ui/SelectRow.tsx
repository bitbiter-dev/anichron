import { ChevronDown } from 'lucide-react';
import { useId } from 'react';
import { rowLayout } from './Row';
import { focusVariantOf, tv } from './tv';

export const selectRowStyles = tv({
  base: `${rowLayout} relative gap-3 has-focus-visible:focus-ring-row`,
  variants: focusVariantOf('focus-ring-row'),
});

interface SelectRowProps {
  label: string;
  options: readonly { value: string; label: string }[];
  value: string;
  shown: string | undefined;
  onChange: (value: string) => void;
}

export function SelectRow({ label, options, value, shown, onChange }: SelectRowProps) {
  const id = useId();
  return (
    <div className={selectRowStyles()}>
      <label htmlFor={id} className="flex-1">
        {label}
      </label>
      <span aria-hidden="true" className="font-normal text-fg-muted">
        {shown}
      </span>
      <ChevronDown aria-hidden className="size-5 text-fg-muted" />
      <select
        id={id}
        value={value}
        onChange={(event) => {
          onChange(event.target.value);
        }}
        className="absolute inset-0 size-full cursor-pointer appearance-none opacity-0 outline-none"
      >
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
    </div>
  );
}
