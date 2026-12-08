import type { ParseKeys, TFunction } from 'i18next';
import {
  Ban,
  Circle,
  CircleCheck,
  CirclePlay,
  CirclePlus,
  CircleStop,
  CircleX,
  Clock,
  LoaderCircle,
  type LucideIcon,
} from 'lucide-react';
import type { WorkItem, WorkItemGroup, WorkKind } from '../../api/work-items';
import { failureMessage } from '../../shared/failure';

export function failureOf({ error }: { error: Error | null }): ParseKeys | undefined {
  return failureWith(error, 'workItems.failed');
}

export function failureWith(error: Error | null, fallback: ParseKeys): ParseKeys | undefined {
  return error ? failureMessage(error, fallback) : undefined;
}

export function pollEvery() {
  return 15_000;
}

function cancelling(item: WorkItem) {
  return item.status === 'Running' && item.cancelRequestedAt !== null;
}

export function cancellable(item: WorkItem) {
  return (item.status === 'Queued' || item.status === 'Running') && !cancelling(item);
}

type Status = WorkItem['status'] | 'Cancelling';

export type Tone = 'muted' | 'live' | 'success' | 'danger';

interface Look {
  Icon: LucideIcon;
  tone: Tone;
  spins?: boolean;
}

function lookOf(status: Status): Look {
  const looks: Record<Status, Look> = {
    Queued: { Icon: Clock, tone: 'muted' },
    Running: { Icon: LoaderCircle, tone: 'live', spins: true },
    Cancelling: { Icon: LoaderCircle, tone: 'live' },
    Succeeded: { Icon: CircleCheck, tone: 'success' },
    Failed: { Icon: CircleX, tone: 'danger' },
    Cancelled: { Icon: Ban, tone: 'muted' },
  };
  return looks[status];
}

export function statusOf(item: WorkItem) {
  const status = cancelling(item) ? 'Cancelling' : item.status;
  return { label: `workItems.statuses.${status}` as const, ...lookOf(status) };
}

export function kindLabel(kind: WorkKind) {
  return `workItems.kinds.${kind}` as const;
}

export function kindOf(t: TFunction, item: WorkItem) {
  return t(kindLabel(item.kind));
}

export function workItemTimeFormat() {
  return { dateStyle: 'medium', timeStyle: 'short' } as const;
}

export function itemLabel(t: TFunction, item: WorkItem) {
  return {
    kind: kindOf(t, item),
    at: new Date(item.requestedAt),
    formatParams: { at: workItemTimeFormat() },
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

export function instantOf(t: TFunction, text: string) {
  return formatted(t, text, dayAndTimeFormat);
}

export function soonOf(t: TFunction, text: string) {
  return formatted(t, text, (at) =>
    at.toDateString() === new Date().toDateString() ? timeFormat() : dayAndTimeFormat(at),
  ).text;
}

function shownAt(item: WorkItem) {
  return item.finishedAt ?? item.requestedAt;
}

export function dateOf(t: TFunction, item: WorkItem) {
  return instantOf(t, shownAt(item));
}

export function widthOf(percentage: number | undefined) {
  return `${String(percentage ?? 100)}%`;
}

export function barOf({ status, progress: { done, total } }: WorkItem) {
  if (status !== 'Running') return undefined;
  return total === null
    ? { props: { isIndeterminate: true } }
    : { props: { value: done, maxValue: total }, of: { done, total } };
}

interface Step {
  label: string;
  Icon: LucideIcon;
  tone?: Tone;
  pending?: string;
  time?: Formatted;
  details?: string[];
  error?: string | null;
}

function started(t: TFunction, item: WorkItem, when: (text: string) => Formatted): Step[] {
  const stalled = item.stalls > 0 ? [t('workItems.stalled', { stalls: item.stalls })] : [];
  const step = { label: t('workItems.steps.started'), Icon: CirclePlay };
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
      ],
    },
  ];
}

function ended(t: TFunction, item: WorkItem, when: (text: string) => Formatted): Step[] {
  if (item.finishedAt !== null)
    return [
      {
        label: t(`workItems.statuses.${item.status}`),
        ...lookOf(item.status),
        time: when(item.finishedAt),
        error: item.status === 'Failed' ? item.error : null,
      },
    ];
  if (item.status !== 'Running') return [];
  return [
    {
      label: t('workItems.steps.finished'),
      ...pending(t),
    },
  ];
}

function pending(t: TFunction) {
  return { Icon: Circle, pending: t('workItems.notYet') };
}

function requester(t: TFunction, { requestedByName }: WorkItem) {
  return requestedByName === null
    ? t('workItems.scheduled')
    : t('workItems.requestedBy', { name: requestedByName });
}

export function ownerOf(t: TFunction, { ownerName }: WorkItem) {
  return ownerName === null ? undefined : t('workItems.owner', { name: ownerName });
}

export function timelineOf(t: TFunction, item: WorkItem) {
  const shown = new Date(shownAt(item));
  const when = (text: string) =>
    formatted(t, text, (at) =>
      at.toDateString() === shown.toDateString() ? timeFormat() : dayAndTimeFormat(at),
    );
  const cancelRequested: Step[] =
    item.cancelRequestedAt === null
      ? []
      : [
          {
            label: t('workItems.steps.cancelRequested'),
            Icon: CircleStop,
            time: when(item.cancelRequestedAt),
          },
        ];
  return {
    steps: [
      {
        label: t('workItems.steps.requested'),
        Icon: CirclePlus,
        time: when(item.requestedAt),
        details: [requester(t, item)],
      },
      ...started(t, item, when),
      ...cancelRequested,
      ...ended(t, item, when),
    ],
  };
}

function onText(element: Element) {
  return [...element.childNodes].some((node) => node.nodeType === Node.TEXT_NODE);
}

export function togglesCard(target: Element, open: boolean) {
  const selection = document.getSelection() as Selection;
  if (target.closest('button, [role="alert"]') || selection.toString()) return false;
  return !open || !onText(target);
}

export function sectionLabels(group: WorkItemGroup) {
  return group === 'Active'
    ? ({
        title: 'workItems.sections.active',
        empty: 'workItems.sections.activeEmpty',
        showAll: 'workItems.sections.showAllActive',
      } as const)
    : ({
        title: 'workItems.sections.finished',
        empty: 'workItems.sections.finishedEmpty',
        showAll: 'workItems.sections.showAllFinished',
      } as const);
}
