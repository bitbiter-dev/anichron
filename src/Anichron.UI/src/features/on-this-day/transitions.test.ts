import { createMemoryHistory } from '@tanstack/react-router';
import { expect, it } from 'vitest';
import type { Downloads } from '../../api/media';
import { createTransitions } from './transitions';

it('holds no place while no story is open', () => {
  const transitions = createTransitions(createMemoryHistory(), {} as Downloads);

  expect(() => {
    transitions.hold();
  }).not.toThrow();
});
