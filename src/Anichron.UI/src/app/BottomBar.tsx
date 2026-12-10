import { Link, useRouter } from '@tanstack/react-router';
import { Undo2 } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { roundButton } from '../shared/ui/CloseButton';
import { tv } from '../shared/ui/tv';
import { useBarItems } from './bar-items';
import { useReturnTo } from './screen';
import { useHidesOnScroll } from './use-hides-on-scroll';

export function BottomBar() {
  const { t } = useTranslation();
  const { hidden, show } = useHidesOnScroll();
  const barItems = useBarItems();
  const returnTo = useReturnTo();
  return (
    <nav
      data-hidden={hidden || undefined}
      data-return={returnTo !== undefined || undefined}
      className="pointer-events-none fixed inset-x-4 bottom-(--bottom-bar-bottom) mx-auto flex max-w-[calc(var(--container-xs)+var(--return-room))] items-center transition-transform duration-(--duration-base) data-hidden:translate-y-[calc(100%+var(--bottom-bar-bottom)+0.25rem)]"
    >
      <div className="pointer-events-auto bottom-bar-pill flex h-(--pill-height) max-w-xs flex-1 justify-around rounded-full px-1 py-[calc(--spacing(1)-1px)] glass-card">
        {barItems.map(({ to, search, label, icon: Icon }) => (
          <Link
            key={to}
            to={to}
            search={search}
            activeOptions={{ exact: true }}
            onFocus={show}
            className="flex min-h-11 min-w-16 flex-col items-center justify-center rounded-full px-4 text-small text-fg-muted outline-none focus-visible:focus-ring data-[status=active]:text-accent"
          >
            <Icon aria-hidden className="size-6" />
            {t(label)}
          </Link>
        ))}
      </div>
      <div className="pointer-events-auto return-slot shrink-0">
        {returnTo && <ReturnButton parent={returnTo} show={show} />}
      </div>
    </nav>
  );
}

const returnButton = tv({
  base: `${roundButton} size-(--pill-height) text-accent glass-card transition-[opacity,scale] duration-(--duration-base) starting:scale-75 starting:opacity-0`,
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
