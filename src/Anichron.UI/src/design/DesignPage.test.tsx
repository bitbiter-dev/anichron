import { paintsBlurhashes } from '../test/canvas';
import { render, screen, within } from '@testing-library/react';
import { expect, it } from 'vitest';
import tokens from '../shared/ui/tokens.css?raw';
import { user } from '../test/time';
import { DesignApp } from './DesignApp';

async function renderDesignPage() {
  paintsBlurhashes();
  render(<DesignApp tokens={tokens} />);
  expect(await screen.findByRole('heading', { level: 1, name: 'Anichron design' })).toBeVisible();
}

const motion = () =>
  screen.getByRole('heading', { level: 2, name: 'Motion' }).parentElement as HTMLElement;

const replay = async (name: string) => {
  await user().click(within(motion()).getByRole('button', { name: `Replay ${name}` }));
};

it('renders every section of the design page', async () => {
  await renderDesignPage();

  for (const section of ['Palette', 'Glass', 'Floating glass', 'Motion', 'Components'])
    expect(screen.getByRole('heading', { level: 2, name: section })).toBeVisible();
});

it('replays the tick moving to the next language', async () => {
  await renderDesignPage();
  const chosen = () => within(motion()).getByRole('radio', { checked: true });
  expect(chosen()).toHaveAccessibleName('System (English)');

  await replay('shrink, then pop');
  expect(chosen()).toHaveAccessibleName('English');
  await replay('shrink, then pop');
  await replay('shrink, then pop');
  expect(chosen()).toHaveAccessibleName('System (English)');
});

it('replays the switch flipping', async () => {
  await renderDesignPage();
  const toggle = () => within(motion()).getByRole('switch', { name: 'Year change' });
  expect(toggle()).toBeChecked();

  await replay('pop');
  expect(toggle()).not.toBeChecked();
  await replay('pop');
  expect(toggle()).toBeChecked();
});

it('replays the opening pop from the start', async () => {
  await renderDesignPage();
  const frame = () => motion().querySelector('[data-pop]');
  const first = frame();

  await replay('opening pop');

  expect(frame()).not.toBeNull();
  expect(frame()).not.toBe(first);
});

it('replays the landing spring, which waits for its first replay', async () => {
  await renderDesignPage();
  const landing = () => motion().querySelector('[data-landing]');
  expect(landing()).toBeNull();

  await replay('landing');

  expect(landing()).not.toBeNull();
});

it('opens the dropdown on its chosen kind, with no replay of its own', async () => {
  await renderDesignPage();
  expect(within(motion()).queryByRole('button', { name: 'Replay sheet' })).toBeNull();

  await user().click(within(motion()).getByRole('button', { name: /Kind$/ }));

  expect(
    within(await screen.findByRole('listbox')).getByRole('option', { selected: true }),
  ).toHaveAccessibleName('Burst detection');
});

it('replays the error, alert and status rising in', async () => {
  await renderDesignPage();
  const shown = () => within(motion()).getByText('Fill in this field.');
  const before = shown();

  await replay('rise');

  expect(shown()).not.toBe(before);
  expect(within(motion()).getByText('The username, email or password is wrong.')).toBeVisible();
  expect(within(motion()).getByText('Too many attempts from this device.')).toBeVisible();
  expect(within(motion()).getByText('You can try again in 3 seconds.')).toBeVisible();
});
