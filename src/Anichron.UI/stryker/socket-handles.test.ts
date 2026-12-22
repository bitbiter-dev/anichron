import assert from 'node:assert/strict';
import { test } from 'node:test';
import { setImmediate } from 'node:timers/promises';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { closeSocketHandles, stopClosingSocketHandles } from './socket-handles.ts';

const url = 'http://localhost/sockets';

async function tcpHandlesOnceClosed() {
  await setImmediate();
  await setImmediate();
  return process.getActiveResourcesInfo().filter((resource) => resource === 'TCPSocketWrap').length;
}

async function handlesLeftByOneRequest() {
  const server = setupServer(http.get(url, () => HttpResponse.json({})));
  server.listen({ onUnhandledFrame: 'error' });
  try {
    const before = await tcpHandlesOnceClosed();
    await (await fetch(url, { headers: { connection: 'close' } })).text();
    return (await tcpHandlesOnceClosed()) - before;
  } finally {
    server.close();
  }
}

void test('MSW leaves the TCP handle of a socket it answered and closed', async () => {
  assert.equal(await handlesLeftByOneRequest(), 1);
});

void test('closes the TCP handle MSW leaves behind', async () => {
  closeSocketHandles();
  try {
    assert.equal(await handlesLeftByOneRequest(), 0);
  } finally {
    stopClosingSocketHandles();
  }
});
