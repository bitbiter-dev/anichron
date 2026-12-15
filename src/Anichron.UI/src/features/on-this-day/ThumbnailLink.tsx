import { createLink } from '@tanstack/react-router';
import type { ComponentProps } from 'react';
import { mergeProps, usePress } from 'react-aria';

function PressableAnchor({ children, ...props }: ComponentProps<'a'>) {
  const { pressProps, isPressed } = usePress({});
  return (
    <a {...mergeProps(props, pressProps)} data-pressed={isPressed || undefined}>
      {children}
    </a>
  );
}

export const ThumbnailLink = createLink(PressableAnchor);
