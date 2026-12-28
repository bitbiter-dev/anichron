import createClient from 'openapi-fetch';
import { afterAll, beforeEach, describe, expect, it, vi } from 'vitest';
import type { paths } from '../api/generated/v1';
import { noticeGuard } from './notices';

describe('a failure found once the test is over', () => {
  let cleanupsDue = 0;

  beforeEach(() => {
    cleanupsDue += 1;
    return () => {
      cleanupsDue -= 1;
    };
  });

  afterAll(() => {
    expect(cleanupsDue, 'tests whose later hooks were skipped').toBe(0);
  });

  it.fails('fails the test that made an unhandled request', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
    const client = createClient<paths>({ baseUrl: 'http://localhost/' });

    await client.GET('/api/v1/admin/workers').catch(() => undefined);
  });

  it.fails('fails the test whose notices looped', () => {
    const guarded = noticeGuard();
    const notify = (timesLeft: number) => {
      if (timesLeft > 0)
        guarded(() => {
          notify(timesLeft - 1);
        });
    };

    notify(20);
  });
});
