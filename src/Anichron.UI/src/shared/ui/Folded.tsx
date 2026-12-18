import { ChevronDown, type LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { type FoldedOptions, useFolded } from '../use-folded';
import { loadedMotion } from './motion-classes';
import { focusVariant, tv } from './tv';

export const foldAction = tv({
  base: 'flex min-h-12 items-center gap-2 rounded-full px-4 font-semibold text-accent-on-backdrop',
  variants: focusVariant,
});

const toggleStyles = tv({
  base: 'group flex min-h-12 items-center gap-2 rounded-full px-4 text-fg-muted',
  variants: focusVariant,
});

interface FoldActionProps {
  icon: LucideIcon;
  onPress: () => void;
  children: string;
}

export function FoldAction({ icon: Icon, onPress, children }: FoldActionProps) {
  return (
    <Button onPress={onPress} className={(state) => foldAction(state)}>
      <Icon aria-hidden className="size-5" />
      {children}
    </Button>
  );
}

interface FoldedProps<T> extends FoldedOptions {
  label: string;
  items: readonly T[];
  keyOf: (item: T) => string;
  render: (item: T) => ReactNode;
  empty: boolean;
  action?: ReactNode;
  after?: ReactNode;
}

export function Folded<T>({
  label,
  items,
  keyOf,
  render,
  empty,
  action,
  after,
  ...options
}: FoldedProps<T>) {
  const folded = useFolded(options);
  return (
    <>
      <Empty shown={empty} />
      <Rows label={label} rows={folded.shown(items)} keyOf={keyOf} render={render} />
      {folded.whole && after}
      <Foot folds={folded.folds} open={folded.open} toggle={folded.toggle} action={action} />
    </>
  );
}

interface RowsProps<T> {
  label: string;
  rows: readonly T[];
  keyOf: (item: T) => string;
  render: (item: T) => ReactNode;
}

function Rows<T>({ label, rows, keyOf, render }: RowsProps<T>) {
  if (rows.length === 0) return null;
  return (
    <ul aria-label={label} className={`flex flex-col ${loadedMotion}`}>
      {rows.map((item) => (
        <li key={keyOf(item)} className="even:band-stripe">
          {render(item)}
        </li>
      ))}
    </ul>
  );
}

function Empty({ shown }: { shown: boolean }) {
  const { t } = useTranslation();
  return (
    shown && (
      <p className={`px-4 py-3 text-center text-fg-muted ${loadedMotion}`}>{t('library.empty')}</p>
    )
  );
}

interface FootProps {
  folds: boolean;
  open: boolean;
  toggle: () => void;
  action: ReactNode;
}

function Foot({ folds, open, toggle, action }: FootProps) {
  if (!folds && !action) return null;
  return (
    <div className="flex min-h-12 items-center justify-between">
      {folds ? <Toggle open={open} toggle={toggle} /> : <span />}
      {action}
    </div>
  );
}

function Toggle({ open, toggle }: { open: boolean; toggle: () => void }) {
  const { t } = useTranslation();
  return (
    <Button aria-expanded={open} onPress={toggle} className={(state) => toggleStyles(state)}>
      <ChevronDown aria-hidden className="size-5 group-aria-expanded:rotate-180" />
      {t(open ? 'folded.showFewer' : 'folded.showAll')}
    </Button>
  );
}
