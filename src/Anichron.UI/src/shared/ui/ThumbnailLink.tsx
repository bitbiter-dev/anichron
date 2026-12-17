import { createLink } from '@tanstack/react-router';
import type { ComponentProps, ReactNode } from 'react';
import { mergeProps } from 'react-aria/mergeProps';
import { useFocusRing } from 'react-aria/useFocusRing';
import { usePress } from 'react-aria/usePress';
import { usePinned } from './pinned';

export interface Interaction {
  isPressed: boolean;
  isFocusVisible: boolean;
}

interface AnchorProps extends Omit<ComponentProps<'a'>, 'className' | 'children'> {
  look: (state: Interaction) => string;
  face: (state: Interaction) => ReactNode;
}

function PressableAnchor({ look, face, ...props }: AnchorProps) {
  const pin = usePinned('thumbnail');
  const { pressProps, isPressed } = usePress({});
  const { focusProps, ...ring } = useFocusRing();
  const state = pin({ isPressed, ...ring });
  return (
    <a {...mergeProps(props, pressProps, focusProps)} className={look(state)}>
      {face(state)}
    </a>
  );
}

export const ThumbnailLink = createLink(PressableAnchor);
