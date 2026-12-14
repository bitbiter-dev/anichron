import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { useTitleReplaced } from '../shared/top-bar';
import { useScrolled } from './use-scrolled';

interface TopBarProps {
  title: ParseKeys;
  inPage: boolean;
  attachLeading: (slot: HTMLElement | null) => void;
  attachTrailing: (slot: HTMLElement | null) => void;
  attachTitle: (slot: HTMLElement | null) => void;
}

export function TopBar({ title, inPage, attachLeading, attachTrailing, attachTitle }: TopBarProps) {
  const bar = 'box-content h-11 pt-[env(safe-area-inset-top)]';
  return (
    <>
      <div aria-hidden className={`invisible ${bar}`} />
      <header
        data-scrolled={useScrolled() || undefined}
        className={`fixed inset-x-0 top-0 z-10 bg-surface transition-[background-color,backdrop-filter,box-shadow] duration-(--duration-base) data-scrolled:glass-bar ${bar}`}
      >
        <div className="mx-auto grid h-full max-w-(--shell-width) grid-cols-[1fr_auto_1fr] items-center px-2">
          <div ref={attachLeading} className="col-start-1 flex justify-self-start" />
          {!inPage && <Title title={title} attachTitle={attachTitle} />}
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
