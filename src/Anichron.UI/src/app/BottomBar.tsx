import { createLink, useRouter } from '@tanstack/react-router';
import type { LucideIcon } from 'lucide-react';
import type { LinkProps } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { barIcon, Pill, tabLook } from '../shared/ui/Pill';
import { ReturnButton } from '../shared/ui/ReturnButton';
import { AriaLink } from '../shared/ui/RouteLink';
import { focusVariant, pressVariant, tv } from '../shared/ui/tv';
import { AccountButton } from './AccountButton';
import { useBarItems } from './bar-items';
import { type BarSlot, useBarSlot } from './bar-slot';
import { useHidesOnScroll } from './use-hides-on-scroll';
import { useTabSwipe } from './use-tab-swipe';

export function BottomBar() {
  const { t } = useTranslation();
  const { hidden, attach, show } = useHidesOnScroll();
  const barItems = useBarItems();
  const slot = useBarSlot();
  const { tap, pill } = useTabSwipe(barItems);
  return (
    <nav
      ref={attach}
      data-slot={slot !== undefined || undefined}
      className="pointer-events-none fixed slot-row bottom-(--bottom-bar-bottom) flex items-center"
    >
      <Pill
        {...pill}
        hidden={hidden}
        className="pointer-events-auto slot-row-pill data-hidden:translate-y-[calc(100%+var(--bottom-bar-bottom)+0.25rem)]"
      >
        {barItems.map(({ to, search, label, icon: Icon, current }) => (
          <TabLink
            key={to}
            to={to}
            search={search}
            current={current}
            onClick={tap({ to, search })}
            onFocus={show}
            aria-label={t(label)}
            icon={Icon}
          />
        ))}
      </Pill>
      <div className="pointer-events-auto ml-auto shrink-0">
        <SlotButton slot={slot} />
      </div>
    </nav>
  );
}

const tabStyles = tv({
  base: `${tabLook} press`,
  variants: { ...focusVariant, ...pressVariant },
});

interface TabProps extends Omit<LinkProps, 'className' | 'children'> {
  current: 'page' | undefined;
  icon: LucideIcon;
}

export function Tab({ current, icon: Icon, ...props }: TabProps) {
  return (
    <AriaLink {...props} aria-current={current} look={(state) => tabStyles(state)}>
      <Icon aria-hidden className={barIcon} />
    </AriaLink>
  );
}

const TabLink = createLink(Tab);

function SlotButton({ slot }: { slot: BarSlot }) {
  if (typeof slot === 'object') return <ParentButton key="return" parent={slot.parent} />;
  return slot && <AccountButton key="account" />;
}

function ParentButton({ parent }: { parent: string }) {
  const { t } = useTranslation();
  const { back } = useRouter().options.context;
  return (
    <ReturnButton
      label={t('shell.back')}
      onPress={() => {
        back.to(parent);
      }}
    />
  );
}
