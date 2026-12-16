import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { useScrolled } from './use-scrolled';

interface TopBarProps {
  title: ParseKeys | undefined;
  attachLeading: (slot: HTMLElement | null) => void;
  attachTrailing: (slot: HTMLElement | null) => void;
}

export function TopBar({ title, attachLeading, attachTrailing }: TopBarProps) {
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
          {title && <Title title={title} />}
          <div ref={attachTrailing} className="col-start-3 flex justify-self-end" />
        </div>
      </header>
    </>
  );
}

function Title({ title }: { title: ParseKeys }) {
  const { t } = useTranslation();
  return (
    <h1 className="col-start-2 flex min-h-11 min-w-0 items-center font-semibold">
      <span className="truncate">{t(title)}</span>
    </h1>
  );
}
