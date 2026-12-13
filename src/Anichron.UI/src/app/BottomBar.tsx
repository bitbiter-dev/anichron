import { createLink, useRouter } from '@tanstack/react-router';
import { Undo2 } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button, Link, type LinkProps } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { glassButton, roundButton } from '../shared/ui/CloseButton';
import { tv } from '../shared/ui/tv';
import { useBarItems } from './bar-items';
import { useReturnTo } from './screen';
import { useHidesOnScroll } from './use-hides-on-scroll';
import { knobPlace } from './tab-knob';
import { useTabTap } from './use-tab-tap';

export function BottomBar() {
  const { t } = useTranslation();
  const { hidden, show } = useHidesOnScroll();
  const barItems = useBarItems();
  const returnTo = useReturnTo();
  const tap = useTabTap(barItems);
  return (
    <nav
      data-hidden={hidden || undefined}
      data-return={returnTo !== undefined || undefined}
      className="pointer-events-none fixed inset-x-4 bottom-(--bottom-bar-bottom) mx-auto flex max-w-[calc(var(--container-xs)+var(--return-room))] items-center transition-transform duration-(--duration-base) data-hidden:translate-y-[calc(100%+var(--bottom-bar-bottom)+0.25rem)]"
    >
      <TabPill
        current={barItems.map(({ current }) => current)}
        className="pointer-events-auto bottom-bar-pill flex-1"
      >
        {barItems.map(({ to, search, label, icon: Icon, current }) => (
          <TabLink
            key={to}
            to={to}
            search={search}
            current={current}
            onClick={tap({ to, search })}
            onFocus={show}
            className={tabStyles}
          >
            <Icon aria-hidden className="size-6" />
            {t(label)}
          </TabLink>
        ))}
      </TabPill>
      <div className="pointer-events-auto return-slot shrink-0">
        {returnTo && <ReturnButton parent={returnTo} show={show} />}
      </div>
    </nav>
  );
}

const pillStyles = tv({ base: 'flex h-(--pill-height) pill-width rounded-full p-1 glass-card' });

const tabRowStyles = 'relative flex flex-1';

export const tabStyles =
  'relative flex min-h-11 min-w-0 flex-1 flex-col items-center justify-center rounded-full px-2 text-small text-fg outline-none focus-visible:focus-ring press';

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

function TabAnchor({ current, ...props }: LinkProps & { current: 'page' | undefined }) {
  return <Link {...props} aria-current={current} data-status={undefined} />;
}

const TabLink = createLink(TabAnchor);

export const returnButton = tv({
  base: `${roundButton} ${glassButton} size-(--pill-height) starting:scale-75 starting:opacity-0`,
});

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
      <Undo2 aria-hidden className="size-6" />
    </Button>
  );
}
