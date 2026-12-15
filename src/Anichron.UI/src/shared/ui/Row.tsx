import { Link, type LinkProps } from '@tanstack/react-router';
import { ChevronRight, type LucideIcon } from 'lucide-react';
import { useId } from 'react';
import { Button } from 'react-aria-components';

export const rowLayout = 'flex min-h-11 w-full items-center px-4 py-3 font-semibold';

export const rowStyles = `${rowLayout} outline-none focus-visible:focus-ring-row`;

export const rowLinkStyles = `${rowStyles} justify-between gap-3`;

export const linkStyles = 'text-accent outline-none focus-visible:focus-ring';

export function RowChevron() {
  return <ChevronRight aria-hidden className="size-5 text-fg-muted" />;
}

interface RowLinkProps {
  to: LinkProps['to'];
  detail?: string;
  children: string;
}

export function RowLink({ to, detail, children }: RowLinkProps) {
  const detailId = useId();
  return (
    <Link to={to} aria-describedby={detail && detailId} className={rowLinkStyles}>
      <span className="flex-1">{children}</span>
      {detail && (
        <span id={detailId} aria-hidden className="font-normal text-fg-muted">
          {detail}
        </span>
      )}
      <RowChevron />
    </Link>
  );
}

interface RowActionProps {
  icon: LucideIcon;
  onPress: () => void;
  children: string;
}

export function RowAction({ icon: Icon, onPress, children }: RowActionProps) {
  return (
    <Button onPress={onPress} className={rowLinkStyles}>
      <Icon aria-hidden className="size-5 text-accent" />
      <span className="flex-1 text-left">{children}</span>
      <RowChevron />
    </Button>
  );
}

interface RowButtonProps {
  onPress: () => void;
  isDisabled?: boolean;
  children: string;
}

export function RowButton({ onPress, isDisabled, children }: RowButtonProps) {
  return (
    <Button
      onPress={onPress}
      isDisabled={isDisabled}
      className={`${rowStyles} justify-center text-danger disabled:opacity-50`}
    >
      {children}
    </Button>
  );
}
