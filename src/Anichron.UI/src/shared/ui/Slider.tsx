import { useObjectRef } from 'react-aria';
import {
  Label,
  Slider as AriaSlider,
  SliderOutput,
  type SliderState,
  SliderThumb,
  SliderTrackContext,
  useSlottedContext,
} from 'react-aria-components';
import { endsEachInputChange, filled, shownValue } from './slider-values';
import { usePinned } from './pinned';
import { focusVariant, tv } from './tv';
import { type CancelDrag, useCancellableEnd, useThumbDrag } from './use-thumb-drag';

const sliderThumbStyles = tv({
  base: 'top-1/2 size-6 before:absolute before:-inset-2.5 rounded-full bg-surface-raised shadow-(--elevation-resting)',
  variants: { ...focusVariant },
});

const sliderStyles = tv({
  base: 'grid grid-cols-[1fr_auto] gap-x-3 gap-y-1',
  variants: { isDisabled: { true: 'opacity-50' } },
});

interface SliderProps {
  label: string;
  value: number;
  minValue: number;
  maxValue: number;
  step: number;
  valueLabel?: (value: number) => string;
  formatOptions?: Intl.NumberFormatOptions;
  isDisabled?: boolean;
  onChange: (value: number) => void;
  onChangeEnd: (value: number) => void;
  onChangeCancel: (value: number) => void;
}

export function Slider({ label, valueLabel, onChangeEnd, onChangeCancel, ...props }: SliderProps) {
  const ends = useCancellableEnd({ onChangeEnd, onChangeCancel });
  return (
    <AriaSlider {...props} onChangeEnd={ends.onChangeEnd} className={sliderStyles}>
      {({ state }) => (
        <>
          <Label className="text-small font-medium">{label}</Label>
          <SliderOutput className="text-small text-fg-muted tabular-nums">
            {shownValue(state, valueLabel)}
          </SliderOutput>
          <Track state={state} cancelDrag={ends.cancelDrag} />
        </>
      )}
    </AriaSlider>
  );
}

function Track({ state, cancelDrag }: { state: SliderState; cancelDrag: CancelDrag }) {
  const pin = usePinned('slider-thumb');
  const trackRef = useObjectRef(useSlottedContext(SliderTrackContext)?.ref);
  const drag = useThumbDrag(state, trackRef, cancelDrag);
  return (
    <div ref={trackRef} {...endsEachInputChange(state)} className="relative col-span-2 h-11 w-full">
      <span className="absolute top-1/2 h-1 w-full -translate-y-1/2 rounded-full bg-border" />
      <span
        data-testid="slider-fill"
        className="absolute top-1/2 h-1 -translate-y-1/2 rounded-full bg-accent"
        style={filled(state.getThumbPercent(0))}
      />
      <SliderThumb {...drag} className={(state) => sliderThumbStyles(pin(state))} />
    </div>
  );
}
