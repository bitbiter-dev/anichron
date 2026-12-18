import { createLink, useRouter } from '@tanstack/react-router';
import type { LucideIcon } from 'lucide-react';
import type { LinkProps } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { barIcon, Pill, tabLook } from '../shared/ui/Pill';
import { ReturnButton } from '../shared/ui/ReturnButton';
import { AriaLink } from '../shared/ui/RouterLink';
import { focusVariant, pressVariant, tv } from '../shared/ui/tv';
import { AccountButton } from './AccountButton';
import { useBarItems } from './bar-items';
import { type BarSlot, useBarSlot } from './bar-slot';
import { useHidesOnScroll } from './use-hides-on-scroll';
import { useTabSwipe } from './use-tab-swipe';

export function BottomBar() {
  const { t } = useTranslation();
  const { hidden, show } = useHidesOnScroll();
  const barItems = useBarItems();
  const slot = useBarSlot();
  const { tap, pill } = useTabSwipe(barItems);
  return (
    <nav
      data-hidden={hidden || undefined}
      data-slot={slot !== undefined || undefined}
      className="pointer-events-none fixed slot-row bottom-(--bottom-bar-bottom) flex items-center transition-transform duration-(--duration-base) data-hidden:translate-y-[calc(100%+var(--bottom-bar-bottom)+0.25rem)]"
    >
      <Pill {...pill} className="pointer-events-auto slot-row-pill">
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
        <SlotButton slot={slot} show={show} />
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
    <AriaLink {...props} aria-current={current} className={(state) => tabStyles(state)}>
      <Icon aria-hidden className={barIcon} />
    </AriaLink>
  );
}

const TabLink = createLink(Tab);

function SlotButton({ slot, show }: { slot: BarSlot; show: () => void }) {
  if (typeof slot === 'object')
    return <ParentButton key="return" parent={slot.parent} show={show} />;
  return slot && <AccountButton key="account" show={show} />;
}

function ParentButton({ parent, show }: { parent: string; show: () => void }) {
  const { t } = useTranslation();
  const { back } = useRouter().options.context;
  return (
    <ReturnButton
      label={t('shell.back')}
      onPress={() => {
        back.to(parent);
      }}
      onFocus={show}
    />
  );
}
