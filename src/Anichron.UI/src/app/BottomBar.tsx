import { Link, useRouter } from '@tanstack/react-router';
import { Undo2 } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { useBackReplaced } from '../shared/top-bar';
import { roundButton } from '../shared/ui/CloseButton';
import { useBarItems } from './bar-items';
import { useHidesOnScroll } from './use-hides-on-scroll';
import { useScreen } from './screen';

function ReturnButton({ parent, show }: { parent: string; show: () => void }) {
  const { t } = useTranslation();
  const { back } = useRouter().options.context;
  const backReplaced = useBackReplaced();
  if (backReplaced) return null;
  return (
    <Button
      aria-label={t('shell.back')}
      onPress={() => {
        back.to(parent);
      }}
      onFocus={show}
      className={`${roundButton} glass-card`}
    >
      <Undo2 aria-hidden className="size-6" />
    </Button>
  );
}

export function BottomBar() {
  const { t } = useTranslation();
  const { hidden, show } = useHidesOnScroll();
  const barItems = useBarItems();
  const screen = useScreen();
  const parent = screen?.parent;
  return (
    <nav
      data-hidden={hidden || undefined}
      className="fixed inset-x-4 bottom-(--bottom-bar-bottom) mx-auto flex max-w-xs items-center gap-3 transition-transform duration-(--duration-base) data-hidden:translate-y-[calc(100%+var(--bottom-bar-bottom)+0.25rem)]"
    >
      <div className="flex flex-1 justify-around rounded-full p-1 glass-card">
        {barItems.map(({ to, search, label, icon: Icon }) => (
          <Link
            key={to}
            to={to}
            search={search}
            activeOptions={{ exact: true }}
            onFocus={show}
            className="flex min-h-11 min-w-16 flex-col items-center justify-center rounded-full px-4 py-1 text-small text-fg-muted outline-none focus-visible:focus-ring data-[status=active]:text-accent"
          >
            <Icon aria-hidden className="size-6" />
            {t(label)}
          </Link>
        ))}
      </div>
      {parent && <ReturnButton parent={parent} show={show} />}
    </nav>
  );
}
