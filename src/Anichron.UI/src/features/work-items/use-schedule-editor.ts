import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { TFunction } from 'i18next';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { fewestScheduleHours, mostScheduleHours } from '../../api/generated/limits';
import type { WorkSchedule, WorkScheduleLine } from '../../api/work-schedules';
import { actionFailure, type Messages } from '../../shared/messages';
import { everyOf, hoursPerDay, type ScheduleRow, schedulesKey, spanOf } from './use-schedules';
import { soonOf } from './view';

function messages(): Messages {
  return new Map([['invalid_schedule_interval', 'workItems.schedules.edit.invalid']]);
}

function hourMs() {
  return 3_600_000;
}

function nextOf(t: TFunction, line: WorkScheduleLine, moved: number) {
  if (line.state === 'Active') return t('workItems.schedules.now');
  const next = line.nextAt === null ? -Infinity : Date.parse(line.nextAt) + moved * hourMs();
  return next > Date.now()
    ? t('workItems.schedules.next', { at: soonOf(t, new Date(next).toISOString()) })
    : t('workItems.schedules.due');
}

function noteOf(t: TFunction, row: ScheduleRow, chosen: number) {
  if (chosen < fewestScheduleHours)
    return t('workItems.schedules.edit.tooShort', { count: fewestScheduleHours });
  const every = everyOf(t, chosen);
  if (row.first === undefined) return every;
  const next = nextOf(t, row.first, chosen - row.intervalHours);
  return t('workItems.schedules.edit.readBack', { every, next });
}

function replaced(saved: WorkSchedule) {
  return (list: WorkSchedule[] | undefined) =>
    list?.map((schedule) => (schedule.kind === saved.kind ? saved : schedule));
}

export function useScheduleEditor() {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const { t } = useTranslation();
  const [row, setRow] = useState<ScheduleRow>();
  const [days, setDays] = useState(0);
  const [hours, setHours] = useState(0);

  const mutation = useMutation({
    mutationFn: (target: { kind: WorkSchedule['kind']; intervalHours: number }) =>
      api.workSchedules.setInterval(target.kind, target.intervalHours),
    onSuccess: (saved) => {
      queryClient.setQueryData(schedulesKey(), replaced(saved));
      close();
    },
  });

  function close() {
    mutation.reset();
    setRow(undefined);
  }

  function changer(set: (value: number) => void) {
    return (value: number) => {
      mutation.reset();
      set(Number.isNaN(value) ? 0 : value);
    };
  }

  const chosen = days * hoursPerDay() + hours;

  function editing(open: ScheduleRow) {
    const { kind } = open;
    return {
      title: t('workItems.schedules.edit.title', { kind: open.title }),
      note: noteOf(t, open, chosen),
      save: {
        isDisabled: chosen < fewestScheduleHours || mutation.isPending,
        run: () => {
          mutation.mutate({ kind, intervalHours: chosen });
        },
      },
    };
  }

  return {
    editing: row && editing(row),
    start: (open: ScheduleRow) => {
      setRow(open);
      setDays(Math.floor(open.intervalHours / hoursPerDay()));
      setHours(open.intervalHours % hoursPerDay());
    },
    close,
    days: {
      value: days,
      max: Math.floor(mostScheduleHours / hoursPerDay()),
      change: changer(setDays),
    },
    hours: { value: hours, max: hoursPerDay() - 1, change: changer(setHours) },
    failure: mutation.isError
      ? actionFailure(mutation.error, messages(), 'workItems.schedules.edit.failed')
      : undefined,
    bounds: { fewest: spanOf(t, fewestScheduleHours), most: spanOf(t, mostScheduleHours) },
  };
}

export type ScheduleEditorScreen = ReturnType<typeof useScheduleEditor>;
export type Editing = NonNullable<ScheduleEditorScreen['editing']>;
