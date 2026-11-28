import { ChevronUp } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import { Button as AriaButton, ProgressBar } from 'react-aria-components';
import type { WorkItem } from '../../api/work-items';
import { Button } from '../../shared/ui/Button';
import { tv } from '../../shared/ui/tv';
import { useCancel } from './use-cancel';
import { at, barOf, dateOf, resultFields, statusOf, timelineOf, widthOf } from './view';

const iconStyles = tv({
  base: 'size-5 shrink-0 text-fg-muted',
  variants: { danger: { true: 'text-danger' } },
});

export function StatusIcon({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const { label, Icon, danger } = statusOf(item);
  return <Icon role="img" aria-label={t(label)} className={iconStyles({ danger })} />;
}

const fillStyles = tv({
  base: 'h-full rounded-full bg-fg-muted',
  variants: {
    isIndeterminate: {
      true: 'w-1/3 animate-progress-slide motion-reduce:w-full motion-reduce:opacity-50',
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
        {...bar}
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

export function When({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const { dateTime, text } = dateOf(t, item);
  return (
    <time dateTime={dateTime} className="text-small text-fg-muted">
      {text}
    </time>
  );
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
        aria-label={t('workItems.cancelItem', {
          kind: t(`workItems.kinds.${item.kind}`),
          ...at(item.requestedAt),
        })}
        className="px-0"
      >
        {t('workItems.cancel')}
      </Button>
      {cancel.isError && <p role="alert">{t('workItems.cancelFailed')}</p>}
    </div>
  );
}

type Step = ReturnType<typeof timelineOf>['steps'][number];

function StepIcon({ step: { Icon, danger, pending } }: { step: Step }) {
  return (
    <Icon
      role={pending && 'img'}
      aria-label={pending}
      aria-hidden={!pending}
      className={iconStyles({ danger })}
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
          {step.time && (
            <time dateTime={step.time.dateTime} className="text-fg-muted">
              {step.time.text}
            </time>
          )}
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
  const { date, steps } = timelineOf(t, item);
  return (
    <div className="flex flex-col gap-3 pt-2">
      <time dateTime={date.dateTime} className="text-small text-fg-muted">
        {date.text}
      </time>
      <ol className="flex flex-col gap-2">
        {steps.map((step) => (
          <TimelineStep key={step.id} step={step} />
        ))}
      </ol>
      <Result item={item} />
      <AriaButton
        onPress={close}
        aria-label={t('workItems.close', {
          kind: t(`workItems.kinds.${item.kind}`),
          ...at(item.requestedAt),
        })}
        className="flex min-h-11 items-center justify-center self-stretch rounded-full text-fg-muted outline-none focus-visible:focus-ring"
      >
        <ChevronUp aria-hidden className="size-5" />
      </AriaButton>
    </div>
  );
}

function Result({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const fields = resultFields(item.result);
  if (fields.length === 0) return null;
  return (
    <section className="flex flex-col gap-2">
      <h3 className="text-small font-semibold">
        {t(item.resultIsPartial ? 'workItems.partialResult' : 'workItems.result')}
      </h3>
      <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-small">
        {fields.map(({ name, value }) => (
          <div key={name} className="contents">
            <dt className="text-fg-muted">{name}</dt>
            <dd className="break-all">{value}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}
