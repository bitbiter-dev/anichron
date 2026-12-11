// PROTOTYPE, throwaway: the pieces every Admin variant builds on.
import { ChevronLeft, ChevronRight } from 'lucide-react';
import type { ReactNode } from 'react';
import { Skeleton } from '../../shared/ui/Skeleton';
import { backOf, type Folder, go, type Screen, share, type Tone } from './prototype';

export function Band({ children, className = '' }: { children: ReactNode; className?: string }) {
  return <div className={`band -mx-4 flex flex-col py-1 ${className}`}>{children}</div>;
}

export function Heading({ children }: { children: ReactNode }) {
  return <h2 className="mt-2 font-semibold">{children}</h2>;
}

export function Dot({ tone }: { tone: Tone }) {
  return <span aria-hidden data-tone={tone} className="dot size-2 shrink-0 rounded-full" />;
}

export function Status({ tone, children }: { tone: Tone; children: ReactNode }) {
  return (
    <span data-tone={tone} className="status flex items-center gap-1.5 text-small">
      <Dot tone={tone} />
      {children}
    </span>
  );
}

export function RowLink({
  title,
  detail,
  end,
  tone,
  to,
}: {
  title: ReactNode;
  detail?: ReactNode;
  end?: ReactNode;
  tone?: Tone;
  to?: Screen;
}) {
  return (
    <a
      href="#row"
      onClick={go(to)}
      data-tone={tone}
      className="row flex min-h-11 items-center justify-between gap-3 px-4 py-3 outline-none focus-visible:focus-ring-inset"
    >
      <span className="flex min-w-0 flex-1 flex-col">
        <span className="truncate font-semibold">{title}</span>
        {detail && <span className="truncate text-small text-fg-muted">{detail}</span>}
      </span>
      <span className="flex shrink-0 items-center gap-1 text-small text-fg-muted">
        {end}
        <ChevronRight aria-hidden className="size-5" />
      </span>
    </a>
  );
}

export function Pair({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div className="flex items-baseline justify-between gap-3 px-4 py-2.5">
      <dt className="shrink-0 text-fg-muted">{term}</dt>
      <dd className="min-w-0 truncate tabular-nums">{children}</dd>
    </div>
  );
}

export function ShareBar({
  parts,
  whole,
}: {
  parts: { key: string; n: number; tone?: Tone }[];
  whole: number;
}) {
  return (
    <span aria-hidden className="share flex h-2 w-full gap-0.5 overflow-hidden rounded-full">
      {parts.map(({ key, n, tone }) => (
        <span
          key={key}
          data-tone={tone}
          className="share-part h-full rounded-full"
          style={{ flexBasis: `${String(share(n, whole) * 100)}%` }}
        />
      ))}
    </span>
  );
}

export function folderParts(folders: Folder[]): { key: string; n: number; tone?: Tone }[] {
  return folders.map((f) => ({
    key: f.path,
    n: f.count,
    ...(f.disabled && { tone: 'rest' as const }),
  }));
}

export function TopBar({ title, screen }: { title: string; screen: Screen }) {
  return (
    <div className="grid h-14 grid-cols-[1fr_auto_1fr] items-center px-2 pt-6">
      <Back to={backOf(screen)} />
      <span className="font-semibold">{title}</span>
    </div>
  );
}

function Back({ to }: { to: Screen | undefined }) {
  if (!to) return <span />;
  return (
    <a href="#back" aria-label="Back" onClick={go(to)} className="flex items-center text-accent">
      <ChevronLeft aria-hidden className="size-7" />
    </a>
  );
}

export function LoadingScreen() {
  return (
    <div aria-hidden className="flex flex-col gap-5">
      {[3, 2].map((rows) => (
        <Band key={rows}>
          {Array.from({ length: rows }, (_, row) => (
            <div key={row} className="flex flex-col gap-2 px-4 py-3">
              <Skeleton className="h-4 w-28 rounded-full" />
              <Skeleton className="h-3 w-44 rounded-full" />
            </div>
          ))}
        </Band>
      ))}
    </div>
  );
}
