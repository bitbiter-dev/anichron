import { paintsBlurhashes } from '../test/canvas';
import { render, screen, within } from '@testing-library/react';
import { expect, it } from 'vitest';
import tokens from '../shared/ui/tokens.css?raw';
import { advance, user } from '../test/time';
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

const block = (name: string) =>
  within(motion())
    .getByRole('button', { name: `Replay ${name}` })
    .closest('.flex-col') as HTMLElement;

it('replays star turning on with its particles, and off without', async () => {
  await renderDesignPage();
  const particles = () => block('star').querySelectorAll('[data-particle="starred"]');
  const icon = () => block('star').querySelector(`[data-selected] .reaction-icon`);

  await replay('star');
  expect(particles()).toHaveLength(6);
  expect(icon()).not.toBeNull();
  await advance(566);
  expect(particles()).toHaveLength(0);

  await replay('star');

  expect(particles()).toHaveLength(0);
  expect(icon()).toBeNull();
});

it('replays like beating on, and breaking off', async () => {
  await renderDesignPage();
  const heart = () => block('like').querySelector<SVGElement>('.reaction-icon');
  const shards = () => block('like').querySelectorAll('[data-shard]');

  await replay('like');
  await advance(175);
  expect(heart()).toHaveStyle({ transform: 'scale(0.15)' });
  await advance(325);
  expect(block('like').querySelector('[data-selected] .reaction-icon')).not.toBeNull();

  await replay('like');

  expect(shards()).toHaveLength(2);
  expect(block('like').querySelector('[data-selected] .reaction-icon')).toBeNull();
  await advance(466);
  expect(shards()).toHaveLength(0);
});

it('replays hide, drawing the strike after the blink', async () => {
  await renderDesignPage();
  const strikes = () =>
    [...block('hide').querySelectorAll<SVGPathElement>('[data-strike]')].map(
      (strike) => strike.style.strokeDashoffset,
    );

  await replay('hide');

  expect(strikes()).toEqual(['1', '1']);
  await advance(500);
  expect(strikes()).toEqual(['', '']);
});

it('replays the reaction sample from the start', async () => {
  await renderDesignPage();
  const sample = () => within(motion()).getByTestId('reaction-sample');
  const selected = () => sample().querySelectorAll('[data-selected]');
  await advance(550);
  expect(selected()).toHaveLength(2);

  await replay('reaction sample');
  await advance(0);

  expect(selected()).toHaveLength(1);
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
