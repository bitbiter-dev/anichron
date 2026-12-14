import {
  Label,
  Slider as AriaSlider,
  SliderOutput,
  SliderThumb,
  SliderTrack,
} from 'react-aria-components';
import { focusVariant, tv } from './tv';

const sliderStyles = tv({
  base: 'grid grid-cols-[1fr_auto] gap-x-3 gap-y-1',
  variants: { isDisabled: { true: 'opacity-50' } },
});

const thumbStyles = tv({
  base: 'top-1/2 size-6 rounded-full bg-surface-raised shadow-(--shadow-glass)',
  variants: { ...focusVariant },
});

interface SliderProps {
  label: string;
  value: number;
  minValue: number;
  maxValue: number;
  step: number;
  valueLabel: (value: number) => string;
  formatOptions?: Intl.NumberFormatOptions;
  isDisabled?: boolean;
  onChange: (value: number) => void;
  onChangeEnd: (value: number) => void;
}

export function Slider({ label, valueLabel, ...props }: SliderProps) {
  return (
    <AriaSlider {...props} className={sliderStyles}>
      <Label className="text-small font-medium">{label}</Label>
      <SliderOutput className="text-small text-fg-muted tabular-nums">
        {({ state }) => valueLabel(state.getThumbValue(0))}
      </SliderOutput>
      <SliderTrack className="relative col-span-2 h-11 w-full">
        {({ state }) => (
          <>
            <span className="absolute top-1/2 h-1 w-full -translate-y-1/2 rounded-full bg-border" />
            <span
              className="absolute top-1/2 h-1 -translate-y-1/2 rounded-full bg-accent"
              style={{ width: `${String(state.getThumbPercent(0) * 100)}%` }}
            />
            <SliderThumb className={thumbStyles} />
          </>
        )}
      </SliderTrack>
    </AriaSlider>
  );
}
