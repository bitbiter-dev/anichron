import { createLink } from '@tanstack/react-router';
import type { ReactNode } from 'react';
import { Link, type LinkProps, type LinkRenderProps } from 'react-aria-components';

interface AriaLinkProps extends Omit<LinkProps, 'className' | 'children'> {
  look: (state: LinkRenderProps) => string;
  face?: (state: LinkRenderProps) => ReactNode;
  children?: ReactNode;
}

export function AriaLink({ look, face, children, ...props }: AriaLinkProps) {
  return (
    <Link {...props} data-status={undefined} className={look}>
      {face ?? children}
    </Link>
  );
}

export const RouteLink = createLink(AriaLink);
