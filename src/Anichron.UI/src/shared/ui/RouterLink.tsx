import { createLink } from '@tanstack/react-router';
import { Link, type LinkProps } from 'react-aria-components';

export function AriaLink(props: LinkProps) {
  return <Link {...props} data-status={undefined} />;
}

export const RouterLink = createLink(AriaLink);
