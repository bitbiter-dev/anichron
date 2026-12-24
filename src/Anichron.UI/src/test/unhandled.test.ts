import { http, HttpResponse } from 'msw';
import createClient from 'openapi-fetch';
import { beforeEach, expect, it, vi } from 'vitest';
import type { paths } from '../api/generated/v1';
import { server } from './server';
import { forgetUnhandled, stampRequests } from './unhandled';

const client = () => createClient<paths>({ baseUrl: 'http://localhost/' });

let printed: unknown[][];

beforeEach(() => {
  printed = [];
  vi.spyOn(console, 'error').mockImplementation((...parts: unknown[]) => {
    printed.push(parts);
  });
});

it('fails on each unhandled request, naming its method and url', async () => {
  await expect(client().GET('/api/v1/admin/workers')).rejects.toThrow();
  await expect(client().POST('/api/v1/admin/proxy-sweeps')).rejects.toThrow();

  expect(forgetUnhandled()?.message).toBe(
    'no handler answered these requests:\n' +
      'GET http://localhost/api/v1/admin/workers\n' +
      'POST http://localhost/api/v1/admin/proxy-sweeps',
  );
  expect(printed).toHaveLength(2);
});

it('names the test a late request was made in', async () => {
  const current = expect.getState().currentTestName;
  expect.setState({ currentTestName: 'an earlier test' });
  stampRequests();
  const late = client().GET('/api/v1/admin/workers');
  expect.setState({ currentTestName: current });
  stampRequests();
  await expect(late).rejects.toThrow();
  await expect(client().POST('/api/v1/admin/proxy-sweeps')).rejects.toThrow();

  expect(forgetUnhandled()?.message).toBe(
    'no handler answered these requests:\n' +
      'GET http://localhost/api/v1/admin/workers, made in "an earlier test"\n' +
      'POST http://localhost/api/v1/admin/proxy-sweeps',
  );
});

it('forgets the requests it has reported', async () => {
  await expect(client().GET('/api/v1/admin/workers')).rejects.toThrow();
  forgetUnhandled();

  expect(forgetUnhandled()).toBeUndefined();
});

it('passes a request a handler answers, an error included', async () => {
  server.use(http.get('*/api/v1/admin/workers', () => HttpResponse.error()));

  await expect(client().GET('/api/v1/admin/workers')).rejects.toThrow();

  expect(forgetUnhandled()).toBeUndefined();
  expect(printed).toEqual([]);
});

it.fails('fails the test that made an unhandled request', async () => {
  await expect(client().GET('/api/v1/admin/workers')).rejects.toThrow();
});
