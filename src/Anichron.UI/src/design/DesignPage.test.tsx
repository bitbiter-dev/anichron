import { paintsBlurhashes } from '../test/canvas';
import { render, screen, waitFor, within } from '@testing-library/react';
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

it('replays the tick shrinking away and popping back in', async () => {
  await renderDesignPage();
  expect(within(motion()).getByText('Selected')).toBeVisible();

  await replay('pop and shrink');
  expect(within(motion()).getByText('Not selected')).toBeVisible();
  await replay('pop and shrink');
  expect(within(motion()).getByText('Selected')).toBeVisible();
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

it('replays the dialog sheeting in, and out on either button', async () => {
  await renderDesignPage();
  const dialog = () => screen.queryByRole('alertdialog', { name: 'Remove /data/originals/mira?' });
  expect(dialog()).toBeNull();

  await replay('dialog sheet');
  expect(dialog()).toBeVisible();
  await user().click(within(dialog() as HTMLElement).getByRole('button', { name: 'Remove' }));
  expect(dialog()).toBeNull();

  await replay('dialog sheet');
  await user().click(within(dialog() as HTMLElement).getByRole('button', { name: 'Cancel' }));
  expect(dialog()).toBeNull();
});

it('replays the update notice rising in, and out on either button', async () => {
  await renderDesignPage();
  const notice = () => screen.queryByRole('dialog', { name: 'A new version is available' });
  expect(notice()).toBeNull();

  await replay('notice rise');
  expect(notice()).toBeVisible();
  await user().click(within(notice() as HTMLElement).getByRole('button', { name: 'Reload' }));
  expect(notice()).toBeNull();

  await replay('notice rise');
  await user().click(within(notice() as HTMLElement).getByRole('button', { name: 'Later' }));
  expect(notice()).toBeNull();
});

it('opens the info bubble from its button, with no replay of its own', async () => {
  await renderDesignPage();
  expect(within(motion()).queryByRole('button', { name: 'Replay info sheet' })).toBeNull();

  await user().click(within(motion()).getByRole('button', { name: 'What is this?' }));

  expect(screen.getByRole('dialog', { name: 'What is this?' })).toHaveTextContent(
    'What you hide in a story is kept here, out of every story.',
  );
});

it('replays the skeleton giving way to rows that fade in', async () => {
  await renderDesignPage();
  const rows = () => within(motion()).queryByRole('list', { name: 'Folders' });
  expect(rows()).toBeVisible();

  await replay('loaded fade');
  expect(rows()).toBeNull();
  await replay('loaded fade');
  expect(
    within(rows() as HTMLElement)
      .getAllByRole('listitem')
      .map((row) => row.textContent),
  ).toEqual(['/data/originals/mira', '/data/originals/mira/old']);
});

it('replays a tile shrinking out of the grid and coming back', async () => {
  await renderDesignPage();
  const tiles = () =>
    within(motion())
      .getAllByRole('button', { name: /^Photo \d$/ })
      .map((tile) => tile.getAttribute('aria-label'));
  const all = ['Photo 1', 'Photo 2', 'Photo 3', 'Photo 4', 'Photo 5', 'Photo 6'];
  expect(tiles()).toEqual(all);

  await replay('shrink and reflow');
  await waitFor(() => {
    expect(tiles()).toEqual(all.filter((tile) => tile !== 'Photo 2'));
  });
  await replay('shrink and reflow');
  expect(tiles()).toEqual(all);
});

it('replays the action bar rising in and its count popping', async () => {
  await renderDesignPage();
  const bar = () => screen.queryByRole('button', { name: /^Unhide \d$/ });
  expect(bar()).toBeNull();

  await replay('action bar rise');
  const risen = bar();
  expect(risen).toHaveAccessibleName('Unhide 1');
  await replay('action bar rise');
  expect(bar()).not.toBe(risen);

  await replay('count pop');
  expect(bar()).toHaveAccessibleName('Unhide 2');
  expect(within(motion()).getByText('2 selected')).toBeVisible();
});
