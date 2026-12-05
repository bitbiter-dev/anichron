import type { Client } from 'openapi-fetch';
import type { paths } from './generated/v1';
import type { Memory, ShowMemories } from './memories';
import type { Authorized, Call, Session } from './session';

export interface YearGroup {
  year: number;
  memories: Memory[];
}

export interface Day {
  years: YearGroup[];
  seen: boolean;
}

export interface RecentDay {
  date: string;
  year: number;
  memory: Memory;
  seen: boolean;
}

export interface RecentWindow {
  before: string;
  since?: string;
  limit: number;
}

export interface Flashbacks {
  onThisDay(date: string, signal?: AbortSignal): Promise<Day>;
  recentDays(window: RecentWindow, signal?: AbortSignal): Promise<RecentDay[]>;
  markSeen(date: string): Promise<true>;
}

export function createFlashbacks(
  client: Client<paths>,
  authorized: Authorized,
  show: ShowMemories,
  session: Pick<Session, 'onUserChange'>,
): Flashbacks {
  const seenDates = new Set<string>();
  session.onUserChange(() => {
    seenDates.clear();
  });
  const seen = (date: string, onServer: boolean) => onServer || seenDates.has(date);
  return {
    async onThisDay(date, signal) {
      const day = await authorized((init) =>
        client.GET('/api/v1/flashbacks/on-this-day', {
          ...init,
          signal,
          params: { query: { date } },
        }),
      );
      return show((memoryOf) => ({
        years: day.years.map(({ year, assets }) => ({ year, memories: assets.map(memoryOf) })),
        seen: seen(date, day.seen),
      }));
    },
    async recentDays({ before, since, limit }, signal) {
      const recent = await authorized((init) =>
        client.GET('/api/v1/flashbacks/days', {
          ...init,
          signal,
          params: { query: { before, since, limit } },
        }),
      );
      return show((memoryOf) =>
        recent.days.map((day) => ({
          ...day,
          memory: memoryOf(day.memory),
          seen: seen(day.date, day.seen),
        })),
      );
    },
    markSeen(date) {
      seenDates.add(date);
      return authorized(async (init): Promise<Call<true>> => {
        const { response, error } = await client.PUT('/api/v1/flashbacks/days/{date}/seen', {
          ...init,
          params: { path: { date } },
        });
        return { data: response.ok || undefined, error, response };
      });
    },
  };
}
