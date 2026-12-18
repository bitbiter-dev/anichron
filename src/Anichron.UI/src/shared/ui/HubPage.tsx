import type { ReactNode } from 'react';
import { Backdrop } from './Backdrop';
import { tv } from './tv';

const headlineStyles = tv({ base: 'text-headline font-bold tracking-tight wrap-anywhere' });

interface HubPageProps {
  title: string;
  busy?: boolean;
  children: ReactNode;
}

export function HubPage({ title, busy, children }: HubPageProps) {
  return (
    <main
      aria-busy={busy}
      className="flex min-h-[calc(100dvh-6rem)] flex-col gap-8 px-4 pt-[calc(env(safe-area-inset-top)+3.5rem)]"
    >
      <Backdrop />
      <h1 className="sr-only">{title}</h1>
      {children}
    </main>
  );
}

interface HeadlineProps {
  decorative?: boolean;
  className?: string;
  children: ReactNode;
}

export function Headline({ decorative, className, children }: HeadlineProps) {
  return (
    <p aria-hidden={decorative} className={headlineStyles({ class: className })}>
      {children}
    </p>
  );
}
