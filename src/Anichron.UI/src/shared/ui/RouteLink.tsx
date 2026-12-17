import { createLink } from '@tanstack/react-router';
import type { ReactNode } from 'react';
import { Link, type LinkProps, type LinkRenderProps } from 'react-aria-components';

interface AnchorProps extends Omit<LinkProps, 'className' | 'children'> {
  look: (state: LinkRenderProps) => string;
  face?: (state: LinkRenderProps) => ReactNode;
  children?: ReactNode;
}

function Anchor({ look, face, children, ...props }: AnchorProps) {
  return (
    <Link {...props} data-status={undefined} className={look}>
      {face ?? children}
    </Link>
  );
}

export const RouteLink = createLink(Anchor);
