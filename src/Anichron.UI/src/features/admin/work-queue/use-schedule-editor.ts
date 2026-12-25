import { useMutation, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { fewestScheduleHours, mostScheduleHours } from '../../../api/generated/limits';
import type { WorkSchedule, WorkScheduleLine } from '../../../api/admin/work-schedules';
import { actionFailure, type Messages } from '../../../shared/messages';
import { daysAndHours, hoursPerDay, schedulesKey, stateOf, timeOf } from './schedule';
import type { ScheduleRow } from './use-schedules';
import { soonOf } from './view';
import { useDialog } from '../../../shared/use-dialog';
import { useAdminContext } from '../use-admin-context';

function messages(): Messages {
  return new Map([['invalid_schedule_interval', 'workItems.schedules.edit.invalid']]);
}

function hourMs() {
  return 3_600_000;
}

function lengthOf(t: TFunction, intervalHours: number) {
  const { days, hours } = daysAndHours(intervalHours);
  const daysText = t('workItems.schedules.edit.daysLong', { count: days });
  const hoursText = t('workItems.schedules.edit.hoursLong', { count: hours });
  if (days === 0) return hoursText;
  if (hours === 0) return daysText;
  return t('workItems.schedules.edit.daysAndHours', { days: daysText, hours: hoursText });
}

function nextOf(t: TFunction, line: WorkScheduleLine, moved: number) {
  if (stateOf(line).running) return t('workItems.schedules.edit.running');
  const next = timeOf(line) + moved * hourMs();
  return next > Date.now()
    ? t('workItems.schedules.edit.next', { at: soonOf(t, new Date(next).toISOString()) })
    : t('workItems.schedules.edit.due');
}

function noteOf(t: TFunction, row: ScheduleRow, chosen: number) {
  if (chosen < fewestScheduleHours)
    return t('workItems.schedules.edit.tooShort', { length: lengthOf(t, fewestScheduleHours) });
  const length = lengthOf(t, chosen);
  if (row.first === undefined) return t('workItems.schedules.edit.every', { length });
  const next = nextOf(t, row.first, chosen - row.intervalHours);
  return t('workItems.schedules.edit.readBack', { length, next });
}

function replaced(saved: WorkSchedule) {
  return (list: WorkSchedule[] | undefined) =>
    // Stryker disable next-line OptionalChaining
    list?.map((schedule) => (schedule.kind === saved.kind ? saved : schedule));
}

export function useScheduleEditor() {
  const { api } = useAdminContext();
  const queryClient = useQueryClient();
  const { t } = useTranslation();
  const dialog = useDialog<ScheduleRow>();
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

  const { close } = dialog;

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
    editing: dialog.shown && { ...editing(dialog.shown), isOpen: dialog.isOpen },
    start: (open: ScheduleRow) => {
      const length = daysAndHours(open.intervalHours);
      mutation.reset();
      dialog.open(open);
      setDays(length.days);
      setHours(length.hours);
    },
    close,
    days: {
      value: days,
      max: Math.floor(mostScheduleHours / hoursPerDay()),
      change: changer(setDays),
    },
    hours: { value: hours, max: hoursPerDay() - 1, change: changer(setHours) },
    failure: mutation.isError
      ? actionFailure(mutation.error, 'workItems.schedules.edit.failed', messages())
      : undefined,
    bounds: { fewest: lengthOf(t, fewestScheduleHours), most: lengthOf(t, mostScheduleHours) },
  };
}

export type ScheduleEditorScreen = ReturnType<typeof useScheduleEditor>;
export type Editing = NonNullable<ScheduleEditorScreen['editing']>;
