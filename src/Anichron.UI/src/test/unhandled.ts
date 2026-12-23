import { server } from './server';

const made: string[] = [];

server.events.on('request:unhandled', ({ request }) => {
  made.push(`${request.method} ${request.url}`);
});

export function forgetUnhandled() {
  const requests = made.splice(0);
  return requests.length === 0
    ? undefined
    : new Error(`no handler answered these requests:\n${requests.join('\n')}`);
}
