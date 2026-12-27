import { paintsBlurhashes } from '../test/canvas';
import { render, screen, waitFor, within } from '@testing-library/react';
import { expect, it } from 'vitest';
import tokens from '../shared/ui/tokens.css?raw';
import { advance, user } from '../test/time';
import { toastsLeft } from '../test/toasts';
import { DesignApp, DesignFrame } from './DesignApp';
import { Motion } from './Motion';
import { pinnedEntries } from './pinned-entries';

async function renderDesignPage() {
  paintsBlurhashes();
  render(<DesignApp tokens={tokens} />);
  expect(await screen.findByRole('heading', { level: 1, name: 'Anichron design' })).toBeVisible();
}

async function renderMotion() {
  paintsBlurhashes();
  const page = () => (
    <section aria-label="Motion">
      <Motion />
    </section>
  );
  render(<DesignFrame page={page} />);
  expect(await screen.findByRole('region', { name: 'Motion' })).toBeVisible();
}

const motion = () => screen.getByRole('region', { name: 'Motion' });

const replayedToasts = () =>
  screen.queryAllByRole('alertdialog').filter((toast) => !motion().contains(toast));

const replay = async (name: string) => {
  await user().click(within(motion()).getByRole('button', { name: `Replay ${name}` }));
};

it('renders every section of the design page', async () => {
  await renderDesignPage();

  const headings = screen.getAllByRole('heading', { level: 2 });
  const titled = (section: string) => headings.filter((title) => title.textContent === section);
  for (const section of ['Palette', 'Glass', 'Floating glass', 'Motion', 'Components']) {
    expect(titled(section), section).toHaveLength(1);
    expect(titled(section)[0], section).toBeVisible();
  }
  const replays = titled('Motion')[0]?.parentElement as HTMLElement;
  expect(within(replays).getByText('Replay star')).toBeVisible();
});

it('shows every pinned entry in its section, in both themes', async () => {
  await renderDesignPage();
  const headings = screen.getAllByRole('heading', { level: 4 });

  for (const key of Object.keys(pinnedEntries())) {
    const [section, name] = key.split(' / ') as [string, string];
    const sections = headings.filter((title) => title.textContent === section);
    expect(sections, key).toHaveLength(2);
    for (const heading of sections)
      expect(within(heading.parentElement as HTMLElement).getByText(name), key).toBeVisible();
  }
});

it('replays the tick shrinking away and popping back in', async () => {
  await renderMotion();
  expect(within(motion()).getByText('Selected')).toBeVisible();

  await replay('pop and shrink');
  expect(within(motion()).getByText('Not selected')).toBeVisible();
  await replay('pop and shrink');
  expect(within(motion()).getByText('Selected')).toBeVisible();
});

it('replays the switch flipping', async () => {
  await renderMotion();
  const toggle = () => within(motion()).getByRole('switch', { name: 'Year change' });
  expect(toggle()).toBeChecked();

  await replay('pop');
  expect(toggle()).not.toBeChecked();
  await replay('pop');
  expect(toggle()).toBeChecked();
});

it('replays the opening pop from the start', async () => {
  await renderMotion();
  const frame = () => motion().querySelector('[data-pop]');
  const first = frame();

  await replay('opening pop');

  expect(frame()).not.toBeNull();
  expect(frame()).not.toBe(first);
});

it('replays the landing spring, which waits for its first replay', async () => {
  await renderMotion();
  const landing = () => motion().querySelector('[data-landing]');
  expect(landing()).toBeNull();

  await replay('landing');

  expect(landing()).not.toBeNull();
});

const block = (name: string) =>
  within(motion())
    .getByRole('button', { name: `Replay ${name}` })
    .closest('.flex-col') as HTMLElement;

it('spins the star in with thrown stars, turns down a press while it plays, and bursts it when taken back', async () => {
  await renderMotion();
  const star = () => within(block('star')).getByRole('button', { name: 'star', pressed: true });
  const particles = () => block('star').querySelectorAll('[data-particle="starred"]');

  await replay('star');
  expect(particles()).toHaveLength(6);
  await user().click(star());
  expect(star()).toBeInTheDocument();
  await advance(1100);
  expect(particles()).toHaveLength(0);

  await user().click(star());

  expect(particles()).toHaveLength(12);
  expect(block('star').querySelector('.reaction-nova')).not.toBeNull();
  expect(within(block('star')).getByRole('button', { name: 'star' })).toHaveAttribute(
    'aria-pressed',
    'false',
  );
  await advance(1216);
  expect(particles()).toHaveLength(0);
});

it('beats the heart on, and breaks it when taken back', async () => {
  await renderMotion();
  const heart = () => block('like').querySelector<SVGElement>('.reaction-icon');
  const shards = () => block('like').querySelectorAll('[data-shard]');

  await replay('like');
  await advance(175);
  expect(heart()).toHaveStyle({ transform: 'scale(0.15)' });
  await advance(325);
  expect(block('like').querySelector('[data-selected] .reaction-icon')).not.toBeNull();

  await user().click(within(block('like')).getByRole('button', { name: 'like' }));

  expect(shards()).toHaveLength(2);
  expect(block('like').querySelector('[data-selected] .reaction-icon')).toBeNull();
  await advance(1016);
  expect(shards()).toHaveLength(0);
});

it('swells and blinks the eye on hide, from Replay or the eye itself', async () => {
  await renderMotion();
  const eye = () =>
    within(block('hide')).getByRole('button', { name: 'hide' }).firstElementChild as HTMLElement;

  await replay('hide');
  await advance(300);
  expect(eye()).toHaveStyle({ transform: 'scale(1.15, 1.15)' });
  await advance(216);
  expect(eye()).not.toHaveAttribute('style');

  await user().click(within(block('hide')).getByRole('button', { name: 'hide' }));
  await advance(440);

  expect(eye()).toHaveStyle({ transform: 'scale(1.2, 0.1)' });
});

it('replays the reaction sample from the start', async () => {
  await renderMotion();
  const sample = () => within(motion()).getByTestId('reaction-sample');
  const selected = () => sample().querySelectorAll('.reaction-on');
  await advance(550);
  expect(selected()).toHaveLength(2);

  await replay('reaction sample');
  await advance(0);

  expect(selected()).toHaveLength(1);
});

it('opens the dropdown on its chosen kind, with no replay of its own', async () => {
  await renderMotion();
  expect(within(motion()).queryByRole('button', { name: 'Replay sheet' })).toBeNull();

  await user().click(within(motion()).getByRole('button', { name: /Kind$/ }));

  expect(
    within(await screen.findByRole('listbox')).getByRole('option', { selected: true }),
  ).toHaveAccessibleName('Burst detection');
});

it('replays the error, alert and status rising in', async () => {
  await renderMotion();
  const shown = () => within(motion()).getByText('Fill in this field.');
  const before = shown();

  await replay('rise');

  expect(shown()).not.toBe(before);
  expect(within(motion()).getByText('The username, email or password is wrong.')).toBeVisible();
  expect(within(motion()).getByText('Too many attempts from this device.')).toBeVisible();
  expect(within(motion()).getByText('You can try again in 3 seconds.')).toBeVisible();
});

it('replays the dialog sheeting in, and out on either button', async () => {
  await renderMotion();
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
  await renderMotion();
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
  await renderMotion();
  expect(within(motion()).queryByRole('button', { name: 'Replay info sheet' })).toBeNull();

  await user().click(within(motion()).getByRole('button', { name: 'What is this?' }));

  expect(screen.getByRole('dialog', { name: 'What is this?' })).toHaveTextContent(
    'What you hide in a story is kept here, out of every story.',
  );
});

it('replays the skeleton giving way to rows that fade in', async () => {
  await renderMotion();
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
  await renderMotion();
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
  await renderMotion();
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

it('replays two toasts sheeting in, then the older shrinking out of the stack', async () => {
  await renderMotion();
  const toasts = () => replayedToasts().map((toast) => toast.textContent);

  await replay('toast sheet and shrink');
  expect(toasts()).toEqual(['Memory hiddenUndo', 'Password changed.']);

  await advance(999);
  expect(screen.getByRole('alertdialog', { name: 'Password changed.' })).not.toHaveAttribute(
    'data-leaving',
  );
  await advance(1);
  expect(screen.getByRole('alertdialog', { name: 'Password changed.' })).toHaveAttribute(
    'data-leaving',
  );
  await toastsLeft();
  expect(toasts()).toEqual(['Memory hiddenUndo']);

  await replay('toast sheet and shrink');
  expect(toasts()).toEqual(['Memory hiddenUndo', 'Password changed.']);
});

it('lets a replay within the second start afresh, the first one closing nothing', async () => {
  await renderMotion();
  const toasts = replayedToasts;

  await replay('toast sheet and shrink');
  await advance(500);
  await replay('toast sheet and shrink');
  await advance(500);

  expect(toasts().map((toast) => toast.textContent)).toEqual([
    'Memory hiddenUndo',
    'Password changed.',
  ]);
  for (const toast of toasts()) expect(toast).not.toHaveAttribute('data-leaving');
});
