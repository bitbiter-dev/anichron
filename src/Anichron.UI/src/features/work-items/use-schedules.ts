import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { WorkItem } from '../../api/work-items';
import type { WorkSchedule, WorkScheduleLine } from '../../api/work-schedules';
import { useOpen } from './use-open';
import { failureWith, kindLabel, pollEvery, soonOf } from './view';

export function hoursPerDay() {
  return 24;
}

export function schedulesKey() {
  // Stryker disable next-line ArrayDeclaration,StringLiteral
  return ['admin', 'work-schedules'] as const;
}

function tierOf(line: WorkScheduleLine) {
  if (line.served === false) return 0;
  return { Active: 1, Due: 2, Upcoming: 3 }[line.state];
}

function timeOf(line: WorkScheduleLine) {
  return line.nextAt === null ? -Infinity : Date.parse(line.nextAt);
}

function compare(line: WorkScheduleLine, other: WorkScheduleLine) {
  return tierOf(line) - tierOf(other) || timeOf(line) - timeOf(other);
}

function soonest(lines: readonly WorkScheduleLine[]) {
  return lines.toSorted(compare);
}

export function spanOf(t: TFunction, intervalHours: number) {
  const days = Math.floor(intervalHours / hoursPerDay());
  const hours = intervalHours % hoursPerDay();
  if (days === 0) return t('workItems.schedules.spanHours', { hours });
  if (hours === 0) return t('workItems.schedules.spanDays', { days });
  return t('workItems.schedules.spanDaysAndHours', { days, hours });
}

export function everyOf(t: TFunction, intervalHours: number) {
  return t('workItems.schedules.every', { span: spanOf(t, intervalHours) });
}

function whoOf(t: TFunction, { ownerName, rootPath }: WorkScheduleLine) {
  return rootPath === null
    ? ownerName
    : t('workItems.schedules.ownerIn', { owner: ownerName, root: rootPath });
}

function nextOf(t: TFunction, line: WorkScheduleLine, owner: string | undefined) {
  const at = () => soonOf(t, line.nextAt as string);
  if (owner === undefined)
    return {
      Active: () => t('workItems.schedules.now'),
      Due: () => t('workItems.schedules.due'),
      Upcoming: () => t('workItems.schedules.next', { at: at() }),
    }[line.state]();
  return {
    Active: () => t('workItems.schedules.nowFor', { owner }),
    Due: () => t('workItems.schedules.dueFor', { owner }),
    Upcoming: () => t('workItems.schedules.nextFor', { owner, at: at() }),
  }[line.state]();
}

function statusOf(t: TFunction, line: WorkScheduleLine, owner: string | undefined) {
  if (line.served === false)
    return { text: t('workItems.schedules.noWorker', { owner: line.ownerName }), warn: true };
  return {
    text: nextOf(t, line, owner),
    warn: false,
    itemId: line.workItemId ?? undefined,
  };
}

function lineOf(t: TFunction, line: WorkScheduleLine) {
  return {
    key: line.storageConfigId,
    who: whoOf(t, line),
    ...statusOf(t, line, undefined),
  };
}

function summaryOf(t: TFunction, line: WorkScheduleLine | undefined) {
  if (line === undefined) return { text: t('workItems.schedules.noConfigs'), warn: false };
  return statusOf(t, line, line.ownerName ?? undefined);
}

function rowOf(t: TFunction, schedule: WorkSchedule) {
  const lines = soonest(schedule.lines);
  const [first] = lines;
  return {
    kind: schedule.kind,
    title: t(kindLabel(schedule.kind)),
    intervalHours: schedule.intervalHours,
    every: everyOf(t, schedule.intervalHours),
    summary: summaryOf(t, first),
    first,
    expandable: lines.some((line) => line.ownerName !== null),
    lines: lines.map((line) => lineOf(t, line)),
  };
}

function topOf(rows: ReturnType<typeof rowOf>[]) {
  const ranked = rows.flatMap((row) => (row.first ? [{ first: row.first, row }] : []));
  return ranked.toSorted((one, other) => compare(one.first, other.first))[0]?.row;
}

export function useSchedules(show: (item: WorkItem) => void) {
  const { api } = useRouter().options.context;
  const { t } = useTranslation();
  const schedules = useQuery({
    queryKey: schedulesKey(),
    queryFn: ({ signal }) => api.workSchedules.list(signal),
    refetchInterval: pollEvery(),
  });
  const opening = useOpen(show);
  const rows = (schedules.data ?? []).map((schedule) => rowOf(t, schedule));
  return {
    rows,
    top: topOf(rows),
    failure:
      failureWith(schedules.error, 'workItems.schedules.failed') ??
      failureWith(opening.error, 'workItems.schedules.openFailed'),
    open: opening.open,
  };
}

export type SchedulesScreen = ReturnType<typeof useSchedules>;
export type ScheduleRow = SchedulesScreen['rows'][number];
export type ScheduleStatus = ScheduleRow['summary'];
