import { type ReactNode, useId } from 'react';
import { useTranslation } from 'react-i18next';
import { InfoButton } from './InfoButton';
import { tv } from './tv';

const bodyStyles = tv({
  base: '-mx-4 flex flex-col glass-band',
  variants: {
    layout: {
      rows: 'py-1',
      flush: '',
      inset: 'px-4 py-1 max-zoomed:px-0',
      form: 'gap-3 px-8 py-4',
    },
    striped: { true: '*:even:band-stripe' },
  },
  defaultVariants: { layout: 'rows' },
});

interface BandProps {
  title?: string;
  about?: string;
  end?: ReactNode;
  layout?: 'rows' | 'flush' | 'inset' | 'form';
  striped?: boolean;
  className?: string;
  children: ReactNode;
}

export function Band({ title, about, end, layout, striped, className, children }: BandProps) {
  const id = useId();
  return (
    <section aria-labelledby={title && id} className={`flex flex-col gap-2 ${className ?? ''}`}>
      {title && <Heading id={id} title={title} about={about} end={end} />}
      <div className={bodyStyles({ layout, striped })}>{children}</div>
    </section>
  );
}

interface HeadingProps {
  id: string;
  title: string;
  about: string | undefined;
  end: ReactNode;
}

function Heading({ id, title, about, end }: HeadingProps) {
  const { t } = useTranslation();
  return (
    <div className="flex items-center gap-3 px-4 text-small font-semibold text-fg-muted">
      <h2 id={id}>{title}</h2>
      {about && <InfoButton label={t('band.about', { title })}>{about}</InfoButton>}
      <span className="ml-auto min-w-0 truncate font-normal tabular-nums">{end}</span>
    </div>
  );
}
