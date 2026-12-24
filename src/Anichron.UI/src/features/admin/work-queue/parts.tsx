import type { ParseKeys } from 'i18next';
import { ChevronUp, TriangleAlert } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import { Button as AriaButton, ProgressBar } from 'react-aria-components';
import type { WorkItem } from '../../../api/admin/work-items';
import { Button } from '../../../shared/ui/Button';
import { InfoButton } from '../../../shared/ui/InfoButton';
import { linkStyles } from '../../../shared/ui/Row';
import { focusVariant, tv } from '../../../shared/ui/tv';
import type { CrawlCard } from './crawl';
import { type CardsView, resultViewOf, type RowsView } from './result-view';
import type { Row } from './results';
import { summaryOf } from './summary';
import { useCancel } from './use-cancel';
import {
  barOf,
  dateOf,
  type Formatted,
  itemLabel,
  ownerOf,
  statusOf,
  timelineOf,
  widthOf,
} from './view';

const iconStyles = tv({
  base: 'size-5 shrink-0',
  variants: {
    tone: {
      muted: 'text-fg-muted',
      live: 'text-fg',
      success: 'text-success',
      danger: 'text-danger',
    },
    spins: { true: 'animate-spin motion-reduce:animate-none' },
  },
  defaultVariants: { tone: 'muted' },
});

const itemLinkStyles = tv({
  extend: linkStyles,
  base: 'rounded text-left underline',
  variants: { small: { true: 'text-small' } },
});

export const titleButton = tv({ base: 'rounded text-left', variants: focusVariant });

const closeStyles = tv({
  base: 'flex min-h-11 items-center justify-center self-stretch rounded-full text-fg-muted',
  variants: focusVariant,
});

interface ItemLinkProps {
  id: string;
  text: string;
  open: (id: string) => void;
  small?: boolean;
}

export function ItemLink({ id, text, open, small }: ItemLinkProps) {
  return (
    <AriaButton
      onPress={() => {
        open(id);
      }}
      className={(state) => itemLinkStyles({ ...state, small })}
    >
      {text}
    </AriaButton>
  );
}

export function InlineFailure({ failure }: { failure: ParseKeys | undefined }) {
  const { t } = useTranslation();
  return failure && <p className="text-small text-fg-muted">{t(failure)}</p>;
}

export function StatusIcon({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const { label, Icon, tone, spins } = statusOf(item);
  return <Icon role="img" aria-label={t(label)} className={iconStyles({ tone, spins })} />;
}

export function Summary({ item, open }: { item: WorkItem; open: boolean }) {
  const { t } = useTranslation();
  const summary = summaryOf(t, item, open);
  return summary && <p className="text-small text-fg-muted">{summary}</p>;
}

const fillStyles = tv({
  base: 'h-full rounded-full bg-fg-muted',
  variants: {
    isIndeterminate: {
      true: 'max-w-1/3 animate-progress-slide motion-reduce:max-w-full motion-reduce:opacity-50',
    },
  },
});

export function Progress({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const bar = barOf(item);
  if (!bar) return null;
  return (
    <div className="flex items-center gap-3 text-small text-fg-muted">
      <ProgressBar
        aria-label={t('workItems.progress')}
        {...bar.props}
        className="h-1.5 flex-1 overflow-hidden rounded-full bg-skeleton"
      >
        {({ percentage, isIndeterminate }) => (
          <div className={fillStyles({ isIndeterminate })} style={{ width: widthOf(percentage) }} />
        )}
      </ProgressBar>
      {bar.of && <span>{t('workItems.progressOf', bar.of)}</span>}
    </div>
  );
}

export function Shown({ shown: { dateTime, text } }: { shown: Formatted }) {
  return (
    <time dateTime={dateTime} className="text-small text-fg-muted">
      {text}
    </time>
  );
}

export function When({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  return <Shown shown={dateOf(t, item)} />;
}

export function Cancel({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const cancel = useCancel(item);
  return (
    <div className="flex flex-col items-end gap-1">
      <Button
        variant="danger"
        isDisabled={cancel.isPending}
        onPress={() => {
          cancel.mutate();
        }}
        aria-label={t('workItems.cancelItem', itemLabel(t, item))}
        className="px-0"
      >
        {t('workItems.cancel')}
      </Button>
      {cancel.failure && (
        <p key={cancel.failure} role="alert" className="animate-rise">
          {t(cancel.failure)}
        </p>
      )}
    </div>
  );
}

type Step = ReturnType<typeof timelineOf>['steps'][number];

function StepIcon({ step: { Icon, tone, pending } }: { step: Step }) {
  return (
    <Icon
      role={pending && 'img'}
      aria-label={pending}
      aria-hidden={!pending}
      className={iconStyles({ tone })}
    />
  );
}

function TimelineStep({ step }: { step: Step }) {
  return (
    <li className="flex gap-3 text-small">
      <StepIcon step={step} />
      <div className="flex min-w-0 flex-1 flex-col gap-0.5">
        <p className="flex justify-between gap-3">
          <span>{step.label}</span>
          {step.time && <Shown shown={step.time} />}
        </p>
        <StepNotes step={step} />
      </div>
    </li>
  );
}

function StepNotes({ step: { details, error } }: { step: Step }) {
  return (
    <>
      {details?.length ? <p className="text-fg-muted">{details.join(' · ')}</p> : null}
      {error && <pre className="break-all whitespace-pre-wrap">{error}</pre>}
    </>
  );
}

export function Opened({ item, close }: { item: WorkItem; close: () => void }) {
  const { t } = useTranslation();
  const { steps } = timelineOf(t, item);
  const owner = ownerOf(t, item);
  return (
    <div className="flex flex-col gap-3 pt-2">
      {owner && <p className="text-small text-fg-muted">{owner}</p>}
      <ol className="flex flex-col gap-2">
        {steps.map((step) => (
          <TimelineStep key={step.label} step={step} />
        ))}
      </ol>
      <Result item={item} />
      <AriaButton
        onPress={close}
        aria-label={t('workItems.close', itemLabel(t, item))}
        className={(state) => closeStyles(state)}
      >
        <ChevronUp aria-hidden className="size-5" />
      </AriaButton>
    </div>
  );
}

function Result({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const view = resultViewOf(t, item);
  if (!view) return null;
  return (
    <section className="flex flex-col gap-2">
      {'cards' in view ? <CrawlResult {...view} /> : <RowsResult {...view} />}
    </section>
  );
}

function CrawlResult({ heading, cards }: CardsView) {
  return (
    <>
      <h4 className="text-small font-semibold">{heading}</h4>
      <div className="grid grid-cols-2 gap-2">
        {cards.map((card) => (
          <CardView key={card.title} card={card} />
        ))}
      </div>
    </>
  );
}

function CardView({ card }: { card: CrawlCard }) {
  return (
    <section className="flex min-w-0 flex-col gap-1 rounded-field bg-surface p-3">
      <div className="flex items-start justify-between gap-1">
        <h5 className="text-small font-semibold">{card.title}</h5>
        <InfoButton label={card.info.label}>{card.info.text}</InfoButton>
      </div>
      {card.headline && <p className="font-semibold">{card.headline}</p>}
      <Fields rows={card.lines} />
      <CardNotes card={card} />
    </section>
  );
}

function CardNotes({ card: { note, warning } }: { card: CrawlCard }) {
  return (
    <>
      {note && <p className="text-small text-fg-muted">{note}</p>}
      {warning && (
        <p className="flex gap-1 text-small text-danger">
          <TriangleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
          {warning}
        </p>
      )}
    </>
  );
}

function RowsResult({ heading, rows, info }: RowsView) {
  return (
    <>
      <div className="flex items-center justify-between gap-2">
        <h4 className="text-small font-semibold">{heading}</h4>
        {info && <InfoButton label={info.label}>{info.text}</InfoButton>}
      </div>
      <Fields rows={rows} />
    </>
  );
}

function Fields({ rows }: { rows: Row[] }) {
  return (
    <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-small">
      {rows.map(({ label, value }) => (
        <div key={label} className="contents">
          <dt className="text-fg-muted">{label}</dt>
          <dd className="break-all">{value}</dd>
        </div>
      ))}
    </dl>
  );
}
