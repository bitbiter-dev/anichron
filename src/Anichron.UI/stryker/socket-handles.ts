import { subscribe, unsubscribe } from 'node:diagnostics_channel';
import type { Socket } from 'node:net';

interface Opened {
  socket: Socket & { _handle?: { close(): void } | null };
}

function closeItsHandle(message: unknown) {
  const { socket } = message as Opened;
  socket.once('close', () => {
    socket._handle?.close();
  });
}

export function closeSocketHandles() {
  subscribe('net.client.socket', closeItsHandle);
}

export function stopClosingSocketHandles() {
  unsubscribe('net.client.socket', closeItsHandle);
}
