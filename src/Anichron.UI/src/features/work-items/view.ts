import type { UseQueryResult } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import {
  Ban,
  Circle,
  CircleCheck,
  CirclePlay,
  CirclePlus,
  CircleStop,
  CircleX,
  Clock,
  type LucideIcon,
} from 'lucide-react';
import type { WorkItem, WorkItemPage } from '../../api/work-items';
import { failureMessage } from '../../shared/failure';

export function failureOf({ error }: UseQueryResult) {
  return error ? failureMessage(error, 'workItems.failed') : undefined;
}

function cancelling(item: WorkItem) {
  return item.status === 'Running' && item.cancelRequestedAt !== null;
}

export function cancellable(item: WorkItem) {
  return (item.status === 'Queued' || item.status === 'Running') && !cancelling(item);
}

type Status = WorkItem['status'] | 'Cancelling';

function iconOf(status: Status) {
  const icons: Record<Status, LucideIcon> = {
    Queued: Clock,
    Running: CirclePlay,
    Cancelling: CircleStop,
    Succeeded: CircleCheck,
    Failed: CircleX,
    Cancelled: Ban,
  };
  return { Icon: icons[status], danger: status === 'Failed' };
}

export function statusOf(item: WorkItem) {
  const status = cancelling(item) ? 'Cancelling' : item.status;
  return { label: `workItems.statuses.${status}` as const, ...iconOf(status) };
}

export function kindOf(t: TFunction, item: WorkItem) {
  return t(`workItems.kinds.${item.kind}`);
}

export function itemLabel(t: TFunction, item: WorkItem) {
  return {
    kind: kindOf(t, item),
    at: new Date(item.requestedAt),
    formatParams: { at: { dateStyle: 'medium', timeStyle: 'short' } },
  } as const;
}

function timeFormat() {
  return { hour: 'numeric', minute: '2-digit' } as const;
}

function dayFormat(at: Date) {
  const year = at.getFullYear() === new Date().getFullYear() ? undefined : 'numeric';
  return { month: 'short', day: 'numeric', year } as const;
}

function dayAndTimeFormat(at: Date) {
  return { ...dayFormat(at), ...timeFormat() };
}

export interface Formatted {
  dateTime: string;
  text: string;
}

function formatted(
  t: TFunction,
  text: string,
  format: (at: Date) => Intl.DateTimeFormatOptions,
): Formatted {
  const at = new Date(text);
  return { dateTime: text, text: t('workItems.at', { at, formatParams: { at: format(at) } }) };
}

export function dateOf(t: TFunction, item: WorkItem) {
  return formatted(t, item.finishedAt ?? item.requestedAt, dayAndTimeFormat);
}

export function widthOf(percentage: number | undefined) {
  return percentage === undefined ? undefined : `${String(percentage)}%`;
}

export function barOf({ status, progress: { done, total } }: WorkItem) {
  if (status !== 'Running') return undefined;
  return total === null
    ? { props: { isIndeterminate: true } }
    : { props: { value: done, maxValue: total }, of: { done, total } };
}

interface Step {
  id: string;
  label: string;
  Icon: LucideIcon;
  danger?: boolean;
  pending?: string;
  time?: Formatted;
  details?: string[];
  error?: string | null;
}

function started(t: TFunction, item: WorkItem, when: (text: string) => Formatted): Step[] {
  const stalled = item.stalls > 0 ? [t('workItems.stalled', { stalls: item.stalls })] : [];
  const step = { id: 'started', label: t('workItems.steps.started'), Icon: CirclePlay };
  if (item.startedAt === null)
    return item.status === 'Queued' ? [{ ...step, ...pending(t), details: stalled }] : [];
  return [
    {
      ...step,
      time: when(item.startedAt),
      details: [
        ...(item.claimedBy === null ? [] : [item.claimedBy]),
        ...(item.attempt > 1 ? [t('workItems.attempt', { attempt: item.attempt })] : []),
        ...stalled,
        ...(item.status === 'Running' && item.progress.note ? [item.progress.note] : []),
      ],
    },
  ];
}

function ended(t: TFunction, item: WorkItem, when: (text: string) => Formatted): Step[] {
  if (item.finishedAt !== null)
    return [
      {
        id: 'ended',
        label: t(`workItems.statuses.${item.status}`),
        ...iconOf(item.status),
        time: when(item.finishedAt),
        error: item.status === 'Failed' ? item.error : null,
      },
    ];
  if (item.status !== 'Running') return [];
  return [
    {
      id: 'ended',
      label: t('workItems.steps.finished'),
      ...pending(t),
    },
  ];
}

function pending(t: TFunction) {
  return { Icon: Circle, pending: t('workItems.notYet') };
}

export function timelineOf(t: TFunction, item: WorkItem) {
  const first = new Date(item.requestedAt);
  const when = (text: string) =>
    formatted(t, text, (at) =>
      at.toDateString() === first.toDateString() ? timeFormat() : dayAndTimeFormat(at),
    );
  const cancelRequested: Step[] =
    item.cancelRequestedAt === null
      ? []
      : [
          {
            id: 'cancelRequested',
            label: t('workItems.steps.cancelRequested'),
            Icon: CircleStop,
            time: when(item.cancelRequestedAt),
          },
        ];
  return {
    date: formatted(t, item.requestedAt, dayFormat),
    steps: [
      {
        id: 'requested',
        label: t('workItems.steps.requested'),
        Icon: CirclePlus,
        time: when(item.requestedAt),
      },
      ...started(t, item, when),
      ...cancelRequested,
      ...ended(t, item, when),
    ],
  };
}

function onText(element: Element) {
  return [...element.childNodes].some(
    (node) => node.nodeType === Node.TEXT_NODE && node.textContent?.trim(),
  );
}

export function togglesCard(target: Element, open: boolean) {
  if (target.closest('button, [role="alert"]') || document.getSelection()?.toString()) return false;
  return !open || !onText(target);
}

export function resultFields(result: unknown) {
  return Object.entries(result ?? {}).map(([name, value]) => ({
    name,
    value: typeof value === 'string' ? value : JSON.stringify(value),
  }));
}

export function pagesAround({ page, pageSize, total }: WorkItemPage) {
  return {
    newer: page - 1 || undefined,
    older: page * pageSize < total ? page + 1 : undefined,
  };
}
