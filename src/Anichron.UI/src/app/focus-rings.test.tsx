import { fireEvent, screen, waitFor } from '@testing-library/react';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { axeResults } from '../test/axe';
import { refreshFails, refreshSucceeds } from '../test/handlers/auth';
import {
  memory,
  onThisDayAnswers,
  recentDaysAnswers,
  recentDaysOf,
  yearGroup,
} from '../test/handlers/flashbacks';
import { renderApp } from '../test/render-app';
import { ringsIn } from '../test/rings';
import { server } from '../test/server';
import { advance, user } from '../test/time';

const yearsOf = (date: string) =>
  date === '2026-11-08'
    ? [
        yearGroup(
          2025,
          memory('0199a1b2-c3d4-7e5f-8a9b-000000001108', 2025),
          memory('0198a1b2-c3d4-7e5f-8a9b-000000001108', 2025),
        ),
      ]
    : [];

beforeEach(() => {
  vi.setSystemTime(new Date(2026, 10, 11, 8));
  server.use(
    refreshSucceeds(),
    onThisDayAnswers(yearsOf),
    recentDaysAnswers(recentDaysOf(yearsOf)),
  );
});

const button = (name: string) => screen.getByRole('button', { name });
const rings = () => ringsIn(document);

function focus(control: HTMLElement) {
  act(() => {
    control.blur();
    control.focus();
  });
}

async function openByLink() {
  const rendered = renderApp('/day/2026-11-08');
  await screen.findByRole('dialog');
  await waitFor(() => {
    expect(document.querySelector('img[src^="memory:"]')).not.toBeNull();
  });
  await advance(100);
  return rendered;
}

async function tabTo(control: HTMLElement) {
  await user().keyboard('{Tab}');
  focus(control);
  expect(rings()).toEqual([control]);
}

describe('a story opened by its address', () => {
  it('shows no ring on its focused pause button or its side zones', async () => {
    const { container } = await openByLink();

    expect(button('Pause')).toHaveFocus();
    expect(rings()).toEqual([]);
    for (const name of ['Previous', 'Next', 'Pause']) {
      focus(button(name));
      expect(rings()).toEqual([]);
    }
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows no ring for a key let go that was pressed before it opened', async () => {
    await openByLink();

    fireEvent.keyUp(button('Pause'), { key: 'Enter' });

    expect(rings()).toEqual([]);
  });
});

describe('the focus ring', () => {
  it('shows after a key press, until the next press of a pointer', async () => {
    await openByLink();

    for (const pointerType of ['touch', 'mouse']) {
      await tabTo(button('Next'));
      fireEvent.pointerDown(document.body, { pointerId: 1, pointerType });
      expect(rings()).toEqual([]);
      focus(button('Pause'));
      expect(rings()).toEqual([]);
    }
  });

  it('stays hidden when a key is let go after the press of a pointer', async () => {
    await openByLink();
    await tabTo(button('Next'));

    fireEvent.pointerDown(document.body, { pointerId: 1, pointerType: 'touch' });
    fireEvent.keyUp(button('Next'), { key: 'Tab' });

    expect(rings()).toEqual([]);
  });

  it('stays as it was on a text field reached with no key, through typing', async () => {
    server.use(refreshFails());
    renderApp('/login');
    const field = await screen.findByLabelText('Username or email');
    fireEvent.click(document.body, { detail: 0 });
    focus(field);
    expect(rings()).toEqual([field]);

    await user().keyboard('m');

    expect(rings()).toEqual([field]);
  });

  it.each([
    ['Enter', '{Enter}'],
    ['the space bar', ' '],
  ])('stays on a button pressed with %s', async (_, key) => {
    await openByLink();
    await tabTo(button('Pause'));

    await user().keyboard(key);

    expect(rings()).toEqual([button('Play')]);
  });

  it.each([
    ['keydown', fireEvent.keyDown],
    ['keypress', fireEvent.keyPress],
    ['keyup', fireEvent.keyUp],
  ])('stays through a click the browser sends on %s', async (_, fire) => {
    await openByLink();
    await tabTo(button('Next'));
    await advance(1000);

    fire(button('Next'), { key: 'Enter', charCode: 13 });
    fireEvent.click(button('Next'), { detail: 0 });

    expect(rings()).toEqual([button('Next')]);
  });

  it('ends when assistive software presses a control', async () => {
    await openByLink();
    await tabTo(button('Next'));
    await advance(1000);

    fireEvent.click(button('Next'), { detail: 0 });

    expect(rings()).toEqual([]);
    focus(button('Pause'));
    expect(rings()).toEqual([]);
  });

  it('shows on no slider focused by a press on its label', async () => {
    renderApp('/settings');
    const slider = await screen.findByRole('slider', { name: 'Blur' });

    await user().click(screen.getByText('Blur'));

    expect(slider).toHaveFocus();
    expect(rings()).toEqual([]);
    focus(slider);
    expect(rings()).toEqual([]);
  });

  it('leaves the page to itself once the app has stopped', async () => {
    const { unmount } = await openByLink();
    unmount();

    expect(document.documentElement).not.toHaveAttribute('data-rings-hidden');
    fireEvent.pointerDown(document.body);
    expect(document.documentElement).not.toHaveAttribute('data-rings-hidden');
  });
});
