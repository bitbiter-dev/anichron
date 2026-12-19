import type { Ref } from 'react';
import { Button, ToggleButton } from 'react-aria-components';
import type { Reaction } from '../../shared/reactions';
import { HideIcon, ReactionIcon } from '../../shared/ui/ReactionIcons';
import { focusVariant, pressVariant, tv } from '../../shared/ui/tv';

const actionStyles = tv({
  base: 'flex size-(--player-action) press items-center justify-center rounded-full',
  variants: { ...focusVariant, ...pressVariant },
});

interface ReactionToggleProps {
  reaction: Reaction;
  label: string;
  isSelected: boolean;
  onChange: (isSelected: boolean) => void;
  reacts: boolean;
  attach: Ref<HTMLSpanElement>;
}

export function ReactionToggle({ reaction, label, reacts, attach, ...props }: ReactionToggleProps) {
  return (
    <ToggleButton
      {...props}
      aria-label={label}
      data-reacts={reacts || undefined}
      className={(state) => actionStyles(state)}
    >
      {({ isSelected }) => (
        <ReactionIcon reaction={reaction} isSelected={isSelected} ref={attach} />
      )}
    </ToggleButton>
  );
}

interface HideButtonProps {
  label: string;
  onPress: () => void;
  attach: Ref<HTMLSpanElement>;
}

export function HideButton({ label, onPress, attach }: HideButtonProps) {
  return (
    <Button aria-label={label} onPress={onPress} className={(state) => actionStyles(state)}>
      <HideIcon ref={attach} />
    </Button>
  );
}
