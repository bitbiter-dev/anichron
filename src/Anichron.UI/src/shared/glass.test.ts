import { describe, expect, it, vi } from 'vitest';
import type { Session } from '../api/session';
import { createGlassChoice } from './glass';
import { createChanges } from './listen';
import type { Settings } from './settings';

function heldSession() {
  const changes = createChanges();
  const session = { user: () => null, onChange: changes.subscribe } as unknown as Session;
  return { session, change: changes.notify };
}

describe('the glass choice', () => {
  it('stops telling a listener about previews and the account once it unsubscribes', () => {
    const { session, change } = heldSession();
    const glass = createGlassChoice({ session }, {} as Settings);
    const listener = vi.fn();

    glass.subscribe(listener)();
    glass.preview({ blur: 3, opacity: 0.5 });
    change();

    expect(listener).not.toHaveBeenCalled();
  });
});
