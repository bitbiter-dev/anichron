// PROTOTYPE, throwaway: the pieces Admin builds on, in #1006's and #1007's language.
import { ChevronRight, Info, type LucideIcon } from 'lucide-react';
import { type CSSProperties, type ReactNode, useState } from 'react';
import { Skeleton } from '../../shared/ui/Skeleton';
import { type Folder, go, type Screen, share, type Tone } from './prototype';

export function Group({
  heading,
  end,
  about,
  children,
}: {
  heading?: string;
  end?: ReactNode;
  about?: string;
  children: ReactNode;
}) {
  return (
    <section className="flex flex-col gap-2">
      <GroupHeading heading={heading} end={end} about={about} />
      <Band>{children}</Band>
    </section>
  );
}

function GroupHeading({
  heading,
  end,
  about,
}: {
  heading?: string;
  end?: ReactNode;
  about?: string;
}) {
  const [tail, setTail] = useState<number | undefined>();
  if (!heading) return null;
  return (
    <div className="relative flex min-h-6 items-center gap-3 px-4 text-small font-semibold text-fg-muted">
      <h2>{heading}</h2>
      <InfoToggle shown={about !== undefined} open={tail !== undefined} openAt={setTail} />
      <span className="ml-auto font-normal tabular-nums">{end}</span>
      <Bubble
        tail={tail}
        text={about}
        close={() => {
          setTail(undefined);
        }}
      />
    </div>
  );
}

export function Band({ children, className = '' }: { children: ReactNode; className?: string }) {
  return <div className={`glassy-band -mx-4 flex flex-col py-1 ${className}`}>{children}</div>;
}

export function Dot({ tone }: { tone: Tone }) {
  return <span aria-hidden data-tone={tone} className="dot size-2 shrink-0 rounded-full" />;
}

export function Status({
  tone,
  calm,
  children,
}: {
  tone: Tone;
  calm?: boolean;
  children: ReactNode;
}) {
  return (
    <span
      data-tone={tone}
      className={`status flex items-center gap-1.5 text-small ${calm ? 'calm' : ''}`}
    >
      <Dot tone={tone} />
      {children}
    </span>
  );
}

interface RowLinkProps {
  title: ReactNode;
  detail?: ReactNode;
  end?: ReactNode;
  to?: Screen;
}

export function RowLink({ title, detail, end, to }: RowLinkProps) {
  return (
    <a
      href="#row"
      onClick={go(to)}
      className="flex min-h-12 items-center justify-between gap-3 px-4 py-3 outline-none focus-visible:focus-ring-inset"
    >
      <span className="flex min-w-0 flex-1 flex-col">
        <span className="truncate font-semibold">{title}</span>
        {detail && <span className="text-small text-fg-muted">{detail}</span>}
      </span>
      <span className="flex shrink-0 items-center gap-1 text-small text-fg-muted">
        {end}
        <ChevronRight aria-hidden className="size-5" />
      </span>
    </a>
  );
}

export interface Part {
  key: string;
  n: number;
  tone?: Tone;
}

export function ShareBar({ parts, whole }: { parts: Part[]; whole: number }) {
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

export function folderParts(folders: Folder[]): Part[] {
  return folders.map((f) => ({ key: f.path, n: f.count, ...(f.disabled && { tone: 'rest' }) }));
}

export function TitleLine({
  title,
  about,
  count,
}: {
  title: string;
  about?: string;
  count?: string;
}) {
  const [tail, setTail] = useState<number | undefined>();
  return (
    <header className="relative flex items-center">
      <h1 className="text-title font-bold">{title}</h1>
      <InfoToggle shown={about !== undefined} open={tail !== undefined} openAt={setTail} />
      <span className="ml-auto text-fg-muted tabular-nums">{count}</span>
      <Bubble
        tail={tail}
        text={about}
        close={() => {
          setTail(undefined);
        }}
      />
    </header>
  );
}

interface InfoToggleProps {
  shown: boolean;
  open: boolean;
  openAt: (tail: number) => void;
}

function InfoToggle({ shown, open, openAt }: InfoToggleProps) {
  if (!shown) return null;
  return (
    <button
      type="button"
      aria-label="What is this?"
      aria-expanded={open}
      className="-my-2 -ml-1 flex size-11 shrink-0 press items-center justify-center rounded-full text-fg-muted outline-none focus-visible:focus-ring aria-expanded:text-fg"
      onClick={(event) => {
        const { offsetLeft, offsetWidth } = event.currentTarget;
        openAt(offsetLeft + offsetWidth / 2);
      }}
    >
      <Info aria-hidden className="size-5" />
    </button>
  );
}

interface BubbleProps {
  tail: number | undefined;
  text: string | undefined;
  close: () => void;
}

function Bubble({ tail, text, close }: BubbleProps) {
  if (tail === undefined) return null;
  return (
    <>
      <button
        type="button"
        aria-label="Close"
        tabIndex={-1}
        className="fixed inset-0 z-20 cursor-default"
        onClick={close}
      />
      <div
        role="dialog"
        aria-label="What is this?"
        style={{ '--tail-x': `${String(tail)}px` } as CSSProperties}
        className="bubble absolute top-full right-0 left-0 z-30 mt-3 rounded-card px-4 py-3"
      >
        {text}
      </div>
    </>
  );
}

interface PillProps {
  icon: LucideIcon;
  label: string;
  danger?: boolean;
  onPress?: () => void;
}

export function Pill({ icon: Icon, label, danger, onPress }: PillProps) {
  return (
    <button
      type="button"
      data-danger={danger || undefined}
      className="pill-action flex min-h-13 press items-center gap-3 rounded-full px-5 font-semibold outline-none focus-visible:focus-ring"
      onClick={onPress}
    >
      <Icon aria-hidden className="size-5" />
      {label}
    </button>
  );
}

export function NothingYet() {
  return (
    <p className="flex flex-1 items-center justify-center pb-16 text-fg-muted">Nothing here yet.</p>
  );
}

export function LoadingScreen() {
  return (
    <div aria-hidden className="flex flex-col gap-8">
      <Skeleton className="h-9 w-56 rounded-full" />
      {[3, 2].map((rows) => (
        <Band key={rows}>
          {Array.from({ length: rows }, (_, row) => (
            <div key={row} className="flex flex-col gap-2 px-4 py-3">
              <Skeleton className="h-4 w-28 rounded-full" />
              <Skeleton className="h-2 w-full rounded-full" />
            </div>
          ))}
        </Band>
      ))}
    </div>
  );
}
