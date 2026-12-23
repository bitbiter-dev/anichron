import { expect } from 'vitest';
import { server } from './server';

const made: { request: string; test: string | undefined }[] = [];

server.events.on('request:unhandled', ({ request }) => {
  made.push({
    request: `${request.method} ${request.url}`,
    test: expect.getState().currentTestName,
  });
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
