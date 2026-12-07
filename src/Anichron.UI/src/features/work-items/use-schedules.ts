import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { ParseKeys, TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { WorkItem } from '../../api/work-items';
import type { WorkSchedule, WorkScheduleLine } from '../../api/work-schedules';
import { failureMessage } from '../../shared/failure';
import { useOpen } from './use-open';
import { kindLabel, soonOf } from './view';

function refetchEvery() {
  return 15_000;
}

function hoursPerDay() {
  return 24;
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

function everyOf(t: TFunction, intervalHours: number) {
  const days = Math.floor(intervalHours / hoursPerDay());
  const hours = intervalHours % hoursPerDay();
  if (days === 0) return t('workItems.schedules.everyHours', { hours });
  if (hours === 0) return t('workItems.schedules.everyDays', { days });
  return t('workItems.schedules.everyDaysAndHours', { days, hours });
}

function whoOf(t: TFunction, { ownerName, rootPath }: WorkScheduleLine) {
  if (ownerName === null) return undefined;
  return rootPath === null
    ? ownerName
    : t('workItems.schedules.ownerIn', { owner: ownerName, root: rootPath });
}

function nextOf(t: TFunction, line: WorkScheduleLine, owner: string | undefined) {
  const at = line.nextAt === null ? '' : soonOf(t, line.nextAt);
  if (owner === undefined)
    return {
      Active: t('workItems.schedules.now'),
      Due: t('workItems.schedules.due'),
      Upcoming: t('workItems.schedules.next', { at }),
    }[line.state];
  return {
    Active: t('workItems.schedules.nowFor', { owner }),
    Due: t('workItems.schedules.dueFor', { owner }),
    Upcoming: t('workItems.schedules.nextFor', { owner, at }),
  }[line.state];
}

function statusOf(t: TFunction, line: WorkScheduleLine, owner: string | undefined) {
  if (line.served === false)
    return { text: t('workItems.schedules.noWorker', { owner: line.ownerName }), warn: true };
  return {
    text: nextOf(t, line, owner),
    warn: false,
    itemId: line.state === 'Active' ? (line.workItemId ?? undefined) : undefined,
  };
}

function lineOf(t: TFunction, line: WorkScheduleLine) {
  return {
    key: line.storageConfigId ?? line.ownerName ?? '',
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
    every: everyOf(t, schedule.intervalHours),
    summary: summaryOf(t, first),
    first,
    expandable: lines.some((line) => line.ownerName !== null),
    lines: lines.filter((line) => line.ownerName !== null).map((line) => lineOf(t, line)),
  };
}

function topOf(rows: ReturnType<typeof rowOf>[]) {
  const ranked = rows.flatMap((row) => (row.first ? [{ first: row.first, row }] : []));
  return ranked.toSorted((one, other) => compare(one.first, other.first))[0]?.row;
}

function failureOf(error: Error | null, fallback: ParseKeys): ParseKeys | undefined {
  return error ? failureMessage(error, fallback) : undefined;
}

export function useSchedules(show: (item: WorkItem) => void) {
  const { api } = useRouter().options.context;
  const { t } = useTranslation();
  const schedules = useQuery({
    // Stryker disable next-line ArrayDeclaration,StringLiteral
    queryKey: ['admin', 'work-schedules'],
    queryFn: ({ signal }) => api.workSchedules.list(signal),
    refetchInterval: refetchEvery(),
  });
  const opening = useOpen(show);
  const rows = (schedules.data ?? []).map((schedule) => rowOf(t, schedule));
  return {
    rows,
    top: topOf(rows),
    failure:
      failureOf(schedules.error, 'workItems.schedules.failed') ??
      failureOf(opening.error, 'workItems.schedules.openFailed'),
    open: opening.open,
  };
}

export type SchedulesScreen = ReturnType<typeof useSchedules>;
export type ScheduleRow = SchedulesScreen['rows'][number];
export type ScheduleStatus = ScheduleRow['summary'];
