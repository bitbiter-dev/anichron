import type { ReactNode } from 'react';
import { Trans, useTranslation } from 'react-i18next';
import { useChangedSinceMount } from '../changed';
import type { Selecting } from '../use-selecting';
import { useStuck } from '../use-stuck';
import { ActionBar } from './ActionBar';
import { Button } from './Button';

interface SelectingProps {
  selecting: Selecting;
}

interface SelectControlsProps extends SelectingProps {
  className?: string;
  loading: boolean;
}

export function SelectControls({ selecting, loading, className }: SelectControlsProps) {
  const { shows } = selecting;
  if (!shows.turn && !loading) return null;
  return (
    <ControlsRow
      attach={selecting.drag.attachControls}
      selecting={selecting.select.selecting}
      className={className}
    >
      {shows.turn && <Controls selecting={selecting} />}
    </ControlsRow>
  );
}

interface ControlsRowProps {
  className?: string | undefined;
  attach: (row: HTMLElement | null) => void;
  selecting: boolean;
  children: ReactNode;
}

function ControlsRow({ attach, selecting, className = '', children }: ControlsRowProps) {
  const { stuck, attach: watch } = useStuck(selecting);
  return (
    <div
      ref={watch}
      data-selecting={selecting || undefined}
      className={`group/row z-1 -mx-4 h-(--select-row-height) data-selecting:sticky data-selecting:top-(--select-row-top) ${className}`}
    >
      <div
        ref={attach}
        data-stuck={stuck}
        className="mx-auto flex h-full max-w-(--shell-width) items-center justify-end group-data-selecting/row:bg-surface data-stuck:fixed data-stuck:inset-x-0 data-stuck:top-(--select-row-top) data-stuck:h-(--select-row-height)"
      >
        {children}
      </div>
    </div>
  );
}

function Controls({ selecting: { select, selectAll, shows } }: SelectingProps) {
  const { t } = useTranslation();
  return (
    <>
      {shows.all && (
        <Button variant="secondary" onPress={selectAll.press} className="px-4">
          {t(selectAll.label)}
        </Button>
      )}
      <Button variant="secondary" onPress={select.turn.press} className="px-4">
        {t(select.turn.label)}
      </Button>
    </>
  );
}

interface SelectionBarProps extends SelectingProps {
  label: 'hidden.unhideCount' | 'removed.forgetCount';
  onPress: () => void;
}

export function SelectionBar({ selecting: { select }, label, onPress }: SelectionBarProps) {
  if (!select.selecting || select.count === 0) return null;
  return <RisenBar count={select.count} label={label} onPress={onPress} />;
}

function RisenBar({
  count,
  label,
  onPress,
}: Omit<SelectionBarProps, 'selecting'> & { count: number }) {
  const pops = useChangedSinceMount(count);
  return (
    <ActionBar>
      <Button onPress={onPress} className="animate-rise">
        <Trans
          parent="span"
          i18nKey={label}
          count={count}
          components={{
            count: (
              <span key={count} className={pops ? 'inline-block animate-pop' : 'inline-block'} />
            ),
          }}
        />
      </Button>
    </ActionBar>
  );
}

export function SelectedCount({ selecting: { select } }: SelectingProps) {
  const { t } = useTranslation();
  return (
    <p aria-live="polite" className="sr-only">
      {select.selecting ? t('select.selected', { count: select.count }) : ''}
    </p>
  );
}
