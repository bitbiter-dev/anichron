import { Label, RadioButton, RadioField, RadioGroup } from 'react-aria-components';
import { knobOn, type knobPlace } from './knob-place';
import { usePinned } from './pinned';
import { focusVariantOf, tv } from './tv';

const segmentStyles = tv({
  base: 'relative flex min-h-11 flex-1 cursor-default items-center justify-center rounded-full px-3 text-small font-medium text-fg-muted transition-colors max-zoomed:px-0 duration-(--duration-base) ease-(--ease-knob)',
  variants: {
    isHovered: { true: 'text-fg' },
    isSelected: { true: 'font-semibold text-fg' },
    ...focusVariantOf('focus-ring', 'transition-none'),
  },
});

const knobStyles =
  'absolute inset-y-0 left-0 rounded-full segment-knob transition-transform duration-(--duration-base) ease-(--ease-knob)';

const groupStyles = tv({ base: 'flex flex-col gap-1.5' });

interface Option<T extends string> {
  value: T;
  label: string;
}

interface SegmentedControlProps<T extends string> {
  label: string;
  options: readonly Option<T>[];
  value: T;
  onChange: (value: T) => void;
  className?: string;
}

export function SegmentedControl<T extends string>({
  label,
  options,
  value,
  onChange,
  className,
}: SegmentedControlProps<T>) {
  return (
    <RadioGroup
      value={value}
      onChange={(chosen) => {
        onChange(chosen as T);
      }}
      orientation="horizontal"
      className={groupStyles({ class: className })}
    >
      <Label className="text-small font-medium">{label}</Label>
      <div className="rounded-full p-1.25 track-well">
        <div className="relative flex">
          <Knob
            place={knobOn(
              options.map((option) => option.value),
              value,
            )}
          />
          {options.map((option) => (
            <Segment key={option.value} option={option} />
          ))}
        </div>
      </div>
    </RadioGroup>
  );
}

function Segment<T extends string>({ option }: { option: Option<T> }) {
  const pin = usePinned('segment', option.value);
  return (
    <RadioField value={option.value} className="flex flex-1 max-zoomed:min-w-0">
      <RadioButton className={(state) => segmentStyles(pin(state))}>{option.label}</RadioButton>
    </RadioField>
  );
}

function Knob({ place }: { place: ReturnType<typeof knobPlace> }) {
  if (!place) return null;
  return <span aria-hidden data-testid="segment-knob" className={knobStyles} style={place} />;
}
