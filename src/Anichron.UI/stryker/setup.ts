import { afterAll, beforeAll } from 'vitest';
import { closeSocketHandles, stopClosingSocketHandles } from './socket-handles.ts';

beforeAll(closeSocketHandles);
afterAll(stopClosingSocketHandles);
