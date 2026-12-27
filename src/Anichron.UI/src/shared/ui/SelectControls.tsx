import { Trans, useTranslation } from 'react-i18next';
import { useChangedSinceMount } from '../changed';
import type { Selecting } from '../use-selecting';
import { ActionBar } from './ActionBar';
import { Button } from './Button';
import { TopBarSlot } from './TopBarSlot';

interface SelectingProps {
  selecting: Selecting;
}

export function SelectControls({ selecting, available }: SelectingProps & { available: boolean }) {
  const { t } = useTranslation();
  const { select, selectAll } = selecting;
  if (!select.selecting)
    return (
      available && (
        <TopBarSlot side="trailing">
          <Button variant="secondary" onPress={select.start} className="px-3">
            {t('select.select')}
          </Button>
        </TopBarSlot>
      )
    );
  return (
    <>
      <TopBarSlot side="leading">
        <Button variant="secondary" onPress={selectAll.press} className="px-3">
          {t(selectAll.deselects ? 'select.deselectAll' : 'select.selectAll')}
        </Button>
      </TopBarSlot>
      <TopBarSlot side="trailing">
        <Button variant="secondary" onPress={select.cancel} className="px-3">
          {t('cancel')}
        </Button>
      </TopBarSlot>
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
