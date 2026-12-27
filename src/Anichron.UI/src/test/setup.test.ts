import createClient from 'openapi-fetch';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';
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
    const client = createClient<paths>({ baseUrl: 'http://localhost/' });

    await expect(client.GET('/api/v1/admin/workers')).rejects.toThrow();
  });

  it.fails('fails the test whose notices looped', () => {
    const guarded = noticeGuard();
    const notifyAgain = () => {
      guarded(notifyAgain);
    };

    notifyAgain();
  });
});
