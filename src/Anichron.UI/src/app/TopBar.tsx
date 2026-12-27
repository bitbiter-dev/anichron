import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { useScrolled } from './use-scrolled';

export function TopBar({ title }: { title: ParseKeys | undefined }) {
  const bar = 'box-content h-(--top-bar-height) pt-[env(safe-area-inset-top)]';
  return (
    <>
      <div aria-hidden className={`invisible ${bar}`} />
      <header
        data-scrolled={useScrolled() || undefined}
        className={`fixed inset-x-0 top-0 z-10 bg-surface transition-[background-color,backdrop-filter,box-shadow] duration-(--duration-base) data-scrolled:glass-bar ${bar}`}
      >
        <div className="mx-auto flex h-full max-w-(--shell-width) items-center justify-center px-2">
          {title && <Title title={title} />}
        </div>
      </header>
    </>
  );
}

function Title({ title }: { title: ParseKeys }) {
  const { t } = useTranslation();
  return (
    <h1 className="flex min-h-11 min-w-0 items-center font-semibold">
      <span className="truncate">{t(title)}</span>
    </h1>
  );
}
