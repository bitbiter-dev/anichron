import { useRouter } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { ChevronLeft } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { useBackReplaced, useTitleReplaced } from '../shared/top-bar';
import { useScrolled } from './use-scrolled';

interface TopBarProps {
  title: ParseKeys;
  parent?: string;
  attachLeading: (slot: HTMLElement | null) => void;
  attachTrailing: (slot: HTMLElement | null) => void;
  attachTitle: (slot: HTMLElement | null) => void;
}

export function TopBar({ title, parent, attachLeading, attachTrailing, attachTitle }: TopBarProps) {
  const backReplaced = useBackReplaced();
  const bar = 'box-content h-11 pt-[env(safe-area-inset-top)]';
  return (
    <>
      <div aria-hidden className={`invisible ${bar}`} />
      <header
        data-scrolled={useScrolled() || undefined}
        className={`fixed inset-x-0 top-0 z-10 bg-surface transition-[background-color,backdrop-filter,box-shadow] duration-(--duration-base) data-scrolled:glass-bar ${bar}`}
      >
        <div className="mx-auto grid h-full max-w-(--shell-width) grid-cols-[1fr_auto_1fr] items-center px-2">
          <div ref={attachLeading} className="col-start-1 flex justify-self-start">
            {parent && !backReplaced && <BackButton parent={parent} />}
          </div>
          <Title title={title} attachTitle={attachTitle} />
          <div ref={attachTrailing} className="col-start-3 flex justify-self-end" />
        </div>
      </header>
    </>
  );
}

interface TitleProps {
  title: ParseKeys;
  attachTitle: (slot: HTMLElement | null) => void;
}

function Title({ title, attachTitle }: TitleProps) {
  const { t } = useTranslation();
  const replaced = useTitleReplaced();
  return (
    <h1 className="col-start-2 flex min-h-11 min-w-0 items-center font-semibold">
      <span ref={attachTitle} className="truncate empty:hidden" />
      {!replaced && <span className="truncate">{t(title)}</span>}
    </h1>
  );
}

function BackButton({ parent }: { parent: string }) {
  const { t } = useTranslation();
  const { back } = useRouter().options.context;
  return (
    <Button
      onPress={() => {
        back.to(parent);
      }}
      className="flex min-h-11 items-center gap-0.5 rounded-full pr-3 text-accent outline-none focus-visible:focus-ring"
    >
      <ChevronLeft aria-hidden className="size-6" />
      {t('shell.back')}
    </Button>
  );
}
