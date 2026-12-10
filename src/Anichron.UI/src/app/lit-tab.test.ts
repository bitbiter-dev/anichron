import { describe, expect, it } from 'vitest';
import { litTab } from './lit-tab';

const tabs = ['/', '/settings'];

describe('the lit tab off the route tree', () => {
  it('is none when the chain ends at a route with no screen', () => {
    expect(litTab('/day/$date', tabs, { '/day/$date': { options: {} } })).toBeUndefined();
  });

  it('is none when the chain ends at a route whose static data has no screen', () => {
    expect(litTab('/x', tabs, { '/x': { options: { staticData: {} } } })).toBeUndefined();
  });

  it('is none when the chain names a parent that is no route', () => {
    const routes = {
      '/x': { options: { staticData: { screen: { title: 'hidden.title', parent: '/y' } } } },
    } as const;

    expect(litTab('/x', tabs, routes)).toBeUndefined();
  });

  it("follows a route's area when it has no screen", () => {
    expect(
      litTab('/day/$date', tabs, { '/day/$date': { options: { staticData: { area: '/' } } } }),
    ).toBe('/');
  });

  it("follows a screen's parent before the route's area", () => {
    const routes = {
      '/x': {
        options: {
          staticData: { screen: { title: 'hidden.title', parent: '/settings' }, area: '/' },
        },
      },
    } as const;

    expect(litTab('/x', tabs, routes)).toBe('/settings');
  });
});
