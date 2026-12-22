import { afterAll, beforeAll } from 'vitest';
import { closeSocketHandles, keepSocketHandles } from './socket-handles.ts';

beforeAll(closeSocketHandles);
afterAll(keepSocketHandles);
