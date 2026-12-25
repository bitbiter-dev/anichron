import type { WorkScheduleLine } from '../../../api/admin/work-schedules';

export function hoursPerDay() {
  return 24;
}

// Stryker disable next-line BlockStatement
export function schedulesKey() {
  // Stryker disable next-line ArrayDeclaration,StringLiteral
  return ['admin', 'work-schedules'] as const;
}

export function daysAndHours(intervalHours: number) {
  return { days: Math.floor(intervalHours / hoursPerDay()), hours: intervalHours % hoursPerDay() };
}

export function timeOf(line: WorkScheduleLine) {
  return line.nextAt === null ? -Infinity : Date.parse(line.nextAt);
}

export function stateOf(line: WorkScheduleLine) {
  return (
    {
      Active: {
        tier: 1,
        next: 'workItems.schedules.now',
        nextFor: 'workItems.schedules.nowFor',
        running: true,
      },
      Due: {
        tier: 2,
        next: 'workItems.schedules.due',
        nextFor: 'workItems.schedules.dueFor',
        running: false,
      },
      Upcoming: {
        tier: 3,
        next: 'workItems.schedules.next',
        nextFor: 'workItems.schedules.nextFor',
        running: false,
      },
    } as const
  )[line.state];
}
