import { createLink, useRouter } from '@tanstack/react-router';
import { Undo2 } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button, Link, type LinkProps } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { tv } from '../shared/ui/tv';
import { AccountButton } from './AccountButton';
import { barIcon, returnButton } from './bar-buttons';
import { useBarItems } from './bar-items';
import { type BarSlot, useBarSlot } from './bar-slot';
import { useHidesOnScroll } from './use-hides-on-scroll';
import { knobPlace } from '../shared/ui/knob-place';
import { useTabTap } from './use-tab-tap';

export function BottomBar() {
  const { t } = useTranslation();
  const { hidden, show } = useHidesOnScroll();
  const barItems = useBarItems();
  const slot = useBarSlot();
  const tap = useTabTap(barItems);
  return (
    <nav
      data-hidden={hidden || undefined}
      data-return={slot !== undefined || undefined}
      className="pointer-events-none fixed inset-x-4 bottom-(--bottom-bar-bottom) mx-auto flex w-fit items-center transition-transform duration-(--duration-base) data-hidden:translate-y-[calc(100%+var(--bottom-bar-bottom)+0.25rem)]"
    >
      <TabPill current={barItems.map(({ current }) => current)} className="pointer-events-auto">
        {barItems.map(({ to, search, label, icon: Icon, current }) => (
          <TabLink
            key={to}
            to={to}
            search={search}
            current={current}
            onClick={tap({ to, search })}
            onFocus={show}
            aria-label={t(label)}
          >
            <Icon aria-hidden className={barIcon()} />
          </TabLink>
        ))}
      </TabPill>
      <div className="pointer-events-auto return-slot shrink-0">
        <SlotButton slot={slot} show={show} />
      </div>
    </nav>
  );
}

const pillStyles = tv({ base: 'flex h-(--pill-height) w-fit rounded-full p-1 glass-card' });

const tabRowStyles = 'relative flex';

const tabStyles =
  'relative flex min-h-11 w-20 shrink-0 items-center justify-center rounded-full text-fg outline-none focus-visible:focus-ring press';

const knobStyles =
  'absolute inset-y-0 left-0 rounded-full tab-knob transition-transform duration-(--duration-base) ease-out';

function TabKnob({ place }: { place: ReturnType<typeof knobPlace> }) {
  if (!place) return null;
  return <span aria-hidden data-testid="tab-knob" className={knobStyles} style={place} />;
}

interface TabPillProps {
  current: readonly ('page' | undefined)[];
  className?: string;
  children: ReactNode;
}

export function TabPill({ current, className, children }: TabPillProps) {
  return (
    <div className={pillStyles({ className })}>
      <div className={tabRowStyles}>
        <TabKnob place={knobPlace(current)} />
        {children}
      </div>
    </div>
  );
}

export function Tab({
  current,
  ...props
}: Omit<LinkProps, 'className'> & { current: 'page' | undefined }) {
  return <Link {...props} aria-current={current} data-status={undefined} className={tabStyles} />;
}

const TabLink = createLink(Tab);

function SlotButton({ slot, show }: { slot: BarSlot; show: () => void }) {
  if (typeof slot === 'object')
    return <ReturnButton key="return" parent={slot.parent} show={show} />;
  return slot && <AccountButton key="account" show={show} />;
}

function ReturnButton({ parent, show }: { parent: string; show: () => void }) {
  const { t } = useTranslation();
  const { back } = useRouter().options.context;
  return (
    <Button
      aria-label={t('shell.back')}
      onPress={() => {
        back.to(parent);
      }}
      onFocus={show}
      className={returnButton()}
    >
      <Undo2 aria-hidden className={barIcon()} />
    </Button>
  );
}
