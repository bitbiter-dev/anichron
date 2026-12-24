import { AsyncLocalStorage } from 'node:async_hooks';
import { expect } from 'vitest';
import { server } from './server';

const runningTest = new AsyncLocalStorage<string>();
const made: { request: string; test: string | undefined }[] = [];

export function asTest<Result>(name: string, run: () => Result) {
  return runningTest.run(name, run);
}

server.events.on('request:unhandled', ({ request }) => {
  made.push({ request: `${request.method} ${request.url}`, test: runningTest.getStore() });
});

export function forgetUnhandled() {
  const current = expect.getState().currentTestName;
  const requests = made
    .splice(0)
    .map(({ request, test }) =>
      test === current ? request : `${request}, made in "${test ?? 'no test'}"`,
    );
  return requests.length === 0
    ? undefined
    : new Error(`no handler answered these requests:\n${requests.join('\n')}`);
}
