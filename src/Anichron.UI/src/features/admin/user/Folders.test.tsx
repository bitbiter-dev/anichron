import { act, fireEvent, screen, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { NewStorageConfig, StorageConfig } from '../../../api/admin/storage-configs';
import { axeResults } from '../../../test/axe';
import { holdExits } from '../../../test/exits';
import {
  adminSession,
  problem,
  problemResponse,
  refreshSucceeds,
} from '../../../test/handlers/auth';
import {
  addStorageConfigAnswers,
  disableStorageConfigAnswers,
  enableStorageConfigAnswers,
  removeStorageConfigAnswers,
  storageConfig,
  storageConfigsAnswers,
} from '../../../test/handlers/storage-configs';
import { userAnswer, userDetail, usersAnswer, viewingAdmin } from '../../../test/handlers/users';
import {
  countsOf,
  inGroups,
  workersAnswers,
  workItem,
  workItemAnswers,
  workItemCounts,
  workItemEvents,
  workItemPages,
  workSchedulesAnswers,
} from '../../../test/handlers/work-items';
import { renderApp } from '../../../test/render-app';
import { secondFinger } from '../../../test/second-finger';
import { motions } from '../../../test/reduced-motion';
import { server } from '../../../test/server';
import { advance, user } from '../../../test/time';

const mira = userDetail({ id: '0199a1b2-c3d4-7e5f-8a9b-0000000000a1', username: 'mira' });
const configId = (n: number) => `0199a1b2-c3d4-7e5f-8a9b-00000000c${String(n).padStart(3, '0')}`;
const stoppingItem = '0199a1b2-c3d4-7e5f-8a9b-000000000077';

const ofMira = (n: number, rootPath: string, overrides: Partial<StorageConfig> = {}) =>
  storageConfig(configId(n), 'mira', rootPath, { ownerId: mira.id, ...overrides });
const ofZoe = (n: number, rootPath: string) =>
  storageConfig(configId(n), 'zoe', rootPath, { ownerId: 'zoe', assetCount: 9 });

let configs: StorageConfig[];
let reads: number;
let personReads: number;

function serve(initial: StorageConfig[]) {
  configs = initial;
  server.use(
    storageConfigsAnswers(() => {
      reads++;
      return configs;
    }),
  );
}

function replace(id: string, change: Partial<StorageConfig>) {
  configs = configs.map((config) => (config.id === id ? { ...config, ...change } : config));
  return configs.find((config) => config.id === id) as StorageConfig;
}

beforeEach(() => {
  reads = 0;
  personReads = 0;
  server.use(
    refreshSucceeds(adminSession),
    usersAnswer(() => [viewingAdmin]),
    userAnswer(
      () => mira,
      () => {
        personReads++;
      },
    ),
    workersAnswers([]),
  );
});

const band = () => within(screen.getByRole('region', { name: 'Storage' }));
const root = () =>
  screen.getByRole('heading', { level: 2, name: 'Storage' }).parentElement?.lastElementChild
    ?.textContent;
const paths = () =>
  within(screen.getByRole('list', { name: 'Storage' }))
    .getAllByRole('listitem')
    .map((row) => row.querySelector('.truncate')?.textContent);
const rowOf = (path: string) =>
  within(screen.getByRole('list', { name: 'Storage' }))
    .getAllByRole('listitem')
    .find((row) => row.querySelector('.truncate')?.textContent === path) as HTMLElement;
const sliderOf = (path: string) => rowOf(path).firstElementChild?.firstElementChild as HTMLElement;
const offsetOf = (path: string) => sliderOf(path).style.transform;
const buttonsOf = (path: string) =>
  within(rowOf(path))
    .queryAllByRole('button')
    .map((button) => button.textContent);
const press = (path: string, name: string) => {
  fireEvent.click(within(rowOf(path)).getByRole('button', { name }));
};
const dialog = () => within(screen.getByRole('alertdialog'));
const settle = async () => {
  for (let step = 0; step < 20; step++) await advance(10);
};
const failure = () => within(screen.getByRole('main')).getAllByRole('alert')[0] as HTMLElement;

async function open() {
  const rendered = renderApp(`/admin/users/${mira.id}`);
  await screen.findByRole('heading', { level: 1, name: 'mira' });
  await settle();
  return rendered;
}

function drag(path: string, from: number, to: number) {
  const slider = sliderOf(path);
  fireEvent.pointerDown(slider, at(from));
  fireEvent.pointerMove(slider, at((from + to) / 2));
  fireEvent.pointerMove(slider, at(to));
  fireEvent.pointerUp(slider, at(to));
}

const at = (clientX: number, clientY = 200) => ({
  clientX,
  clientY,
  pointerId: 1,
  buttons: 1,
});

async function tabInto(path: string) {
  for (let step = 0; step < 100 && !rowOf(path).contains(document.activeElement); step++)
    await user().tab();
}

describe('the Storage band', () => {
  it("shows the person's root beside its heading and each folder under it, with its count or mark", async () => {
    serve([
      ofMira(1, '/data/originals/mira', { assetCount: 1_234 }),
      ofMira(2, '/data/originals/miranda', { served: false }),
      ofMira(3, '/data/originals/mira/old', { isDisabled: true }),
      ofZoe(4, '/data/originals/zoe'),
    ]);
    const { container } = await open();

    expect(root()).toBe('/data/originals');
    expect(paths()).toEqual(['/mira', '/miranda', '/mira/old']);
    expect(band().queryByText('Nothing here yet.')).toBeNull();
    expect(within(rowOf('/mira')).getByText('1,234 photos and videos')).toBeVisible();
    expect(within(rowOf('/miranda')).getByText('Not crawled')).toBeVisible();
    expect(rowOf('/miranda').querySelector('.bg-danger.rounded-full')).not.toBeNull();
    expect(within(rowOf('/mira/old')).getByText('Disabled')).toBeVisible();
    expect(rowOf('/mira/old').querySelector('.bg-fg-muted.rounded-full')).not.toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows a lone folder as / under the whole path', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();

    expect(root()).toBe('/data/originals/mira');
    expect(paths()).toEqual(['/']);
  });

  it('shows no root and says so for a person with no folder', async () => {
    serve([ofZoe(4, '/data/originals/zoe')]);
    await open();

    expect(band().getByText('Nothing here yet.')).toBeVisible();
    expect(
      screen.getByRole('heading', { level: 2, name: 'Storage' }).parentElement,
    ).toHaveTextContent(/^Storage$/);
  });

  it('shows four folders, and the rest with Show all', async () => {
    serve([1, 2, 3, 4, 5].map((n) => ofMira(n, `/data/originals/mira/${String(n)}`)));
    await open();

    expect(paths()).toEqual(['/1', '/2', '/3', '/4']);

    await user().click(band().getByRole('button', { name: 'Show all' }));

    expect(paths()).toEqual(['/1', '/2', '/3', '/4', '/5']);
  });

  it('is busy, with skeleton rows in the band, while the folders load', async () => {
    const answers: ((configs: StorageConfig[]) => void)[] = [];
    server.use(storageConfigsAnswers(() => new Promise((resolve) => answers.push(resolve))));
    const { container } = renderApp(`/admin/users/${mira.id}`);
    await screen.findByRole('heading', { level: 1, name: 'mira' });
    for (let step = 0; answers.length === 0; step++) {
      if (step === 100) throw new Error('the folders were never asked for.');
      await advance(1);
    }

    expect(
      screen.getByRole('region', { name: 'Storage' }).querySelector('.skeleton'),
    ).not.toBeNull();
    expect(band().queryByText('Nothing here yet.')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
    act(() => {
      answers[0]?.([ofMira(1, '/data/originals/mira')]);
    });
    await settle();

    expect(paths()).toEqual(['/']);
    expect(screen.getByRole('region', { name: 'Storage' }).querySelector('.skeleton')).toBeNull();
  });

  it('offers a retry when the folders fail to load', async () => {
    let fails = true;
    server.use(
      storageConfigsAnswers(() =>
        fails ? problemResponse(500, 'internal') : [ofMira(1, '/data/originals/mira')],
      ),
    );
    await open();
    await advance(10_000);

    expect(screen.getByText("Couldn't load the storage configs.")).toBeVisible();
    fails = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    await settle();

    expect(paths()).toEqual(['/']);
  });

  it('keeps the loaded person and folders when a later read fails', async () => {
    let fails = false;
    server.use(
      storageConfigsAnswers(() =>
        fails ? problemResponse(503, 'service_unavailable') : [ofMira(1, '/data/originals/mira')],
      ),
      userAnswer(() => (fails ? problemResponse(503, 'service_unavailable') : mira)),
    );
    const { router } = await open();
    fails = true;
    act(() => {
      void router.options.context.queryClient.invalidateQueries();
    });
    await advance(10_000);

    expect(screen.getByRole('heading', { level: 1, name: 'mira' })).toBeVisible();
    expect(paths()).toEqual(['/']);
    expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull();
  });
});

describe("a folder's actions", () => {
  it('sit behind the row, in reading order, named by the row for assistive tech', async () => {
    serve([ofMira(1, '/data/originals/mira'), ofMira(2, '/data/originals/zoe-mira')]);
    const { container } = await open();

    const actions = within(rowOf('/mira')).getAllByRole('button');
    expect(actions.map((button) => button.textContent)).toEqual(['Disable', 'Remove']);
    expect(sliderOf('/mira')).toHaveAttribute(
      'aria-actions',
      actions.map((button) => button.id).join(' '),
    );
    expect(offsetOf('/mira')).toBe('translateX(0px)');
    expect(within(rowOf('/mira')).getByRole('button', { name: 'Remove' })).toHaveClass('bg-danger');
    expect(within(rowOf('/mira')).getByRole('button', { name: 'Disable' })).toHaveClass(
      'bg-fg-muted',
    );
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('slide into view when one is focused, and back when focus leaves the row', async () => {
    serve([ofMira(1, '/data/originals/mira'), ofMira(2, '/data/originals/zoe-mira')]);
    await open();

    await user().tab();
    await tabInto('/mira');

    expect(document.activeElement).toHaveTextContent('Disable');
    expect(offsetOf('/mira')).toBe('translateX(-176px)');

    await user().tab();
    expect(offsetOf('/mira')).toBe('translateX(-176px)');
    await user().tab();

    expect(rowOf('/zoe-mira').contains(document.activeElement)).toBe(true);
    expect(offsetOf('/mira')).toBe('translateX(0px)');
    expect(offsetOf('/zoe-mira')).toBe('translateX(-176px)');
  });

  it('slide into view on a swipe to the left, and away on a swipe back', async () => {
    serve([ofMira(1, '/data/originals/mira'), ofMira(2, '/data/originals/zoe-mira')]);
    await open();

    drag('/mira', 300, 150);
    expect(offsetOf('/mira')).toBe('translateX(-176px)');

    drag('/zoe-mira', 300, 150);
    expect(offsetOf('/zoe-mira')).toBe('translateX(-176px)');
    expect(offsetOf('/mira')).toBe('translateX(0px)');

    drag('/zoe-mira', 100, 300);
    expect(offsetOf('/zoe-mira')).toBe('translateX(0px)');
  });

  it('follow the finger while it drags, without easing, and ease once it lets go', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(260));

    expect(offsetOf('/')).toBe('translateX(-40px)');
    expect(slider).toHaveAttribute('data-dragging');

    fireEvent.pointerMove(slider, at(330));
    expect(offsetOf('/')).toBe('translateX(0px)');
    fireEvent.pointerMove(slider, at(0));
    expect(offsetOf('/')).toBe('translateX(-176px)');
    fireEvent.pointerUp(slider, at(0));

    expect(slider).not.toHaveAttribute('data-dragging');
    expect(offsetOf('/')).toBe('translateX(-176px)');
  });

  it('hold the pointer from the moment a sideways drag starts', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');
    const capture = vi.spyOn(slider, 'setPointerCapture');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(296));
    expect(capture).not.toHaveBeenCalled();
    fireEvent.pointerMove(slider, at(270));
    expect(capture).toHaveBeenCalledExactlyOnceWith(1);
    fireEvent.pointerMove(slider, at(250));
    fireEvent.pointerUp(slider, at(250));

    expect(capture).toHaveBeenCalledOnce();
  });

  it('stay open on a short drag back, and shut when the finger comes back most of the way', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();

    drag('/', 300, 150);
    drag('/', 100, 150);
    expect(offsetOf('/')).toBe('translateX(-176px)');

    const slider = sliderOf('/');
    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(140));
    fireEvent.pointerMove(slider, at(290));
    fireEvent.pointerUp(slider, at(290));
    expect(offsetOf('/')).toBe('translateX(-176px)');
  });

  it('shut a row the finger opens and brings back in one drag', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(100));
    fireEvent.pointerMove(slider, at(298));
    expect(offsetOf('/')).toBe('translateX(-2px)');
    fireEvent.pointerUp(slider, at(298));

    expect(offsetOf('/')).toBe('translateX(0px)');
  });

  it('leave an open row open when another, shut, is pushed right', async () => {
    serve([ofMira(1, '/data/originals/mira'), ofMira(2, '/data/originals/zoe-mira')]);
    await open();

    drag('/mira', 300, 150);
    drag('/zoe-mira', 100, 300);

    expect(offsetOf('/mira')).toBe('translateX(-176px)');
    expect(offsetOf('/zoe-mira')).toBe('translateX(0px)');
  });

  it('slide away when focus leaves for something outside every row', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();

    await tabInto('/');
    expect(offsetOf('/')).toBe('translateX(-176px)');
    await user().tab();
    await user().tab();

    expect(document.activeElement).toHaveTextContent('Add folder');
    expect(offsetOf('/')).toBe('translateX(0px)');
  });

  it('start to drag once the finger moved ten pixels sideways and further than up or down', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(291));
    expect(slider).not.toHaveAttribute('data-dragging');
    fireEvent.pointerMove(slider, at(290, 202));
    expect(slider).toHaveAttribute('data-dragging');
    fireEvent.pointerUp(slider, at(290, 202));

    fireEvent.pointerDown(slider, at(100));
    fireEvent.pointerMove(slider, at(110, 198));
    expect(slider).toHaveAttribute('data-dragging');
    fireEvent.pointerUp(slider, at(110, 198));

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(280, 220));
    expect(slider).not.toHaveAttribute('data-dragging');
    fireEvent.pointerMove(slider, at(280, 179));
    expect(slider).not.toHaveAttribute('data-dragging');
    fireEvent.pointerUp(slider, at(280, 179));
  });

  it('stay put once the finger went up or down first, however far sideways it goes after', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(300, 210));
    fireEvent.pointerMove(slider, at(150, 210));
    expect(slider).not.toHaveAttribute('data-dragging');
    fireEvent.pointerUp(slider, at(150, 210));

    expect(offsetOf('/')).toBe('translateX(0px)');
  });

  it('follow only the first finger', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');
    const second = secondFinger({ clientX: 100, clientY: 200 });

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(250));
    second.down(slider);
    fireEvent.pointerMove(slider, { ...at(20), pointerId: 2 });
    expect(offsetOf('/')).toBe('translateX(-50px)');
    await second.lift(slider);
    expect(slider).toHaveAttribute('data-dragging');
    fireEvent.pointerCancel(slider, { ...at(20), pointerId: 2 });
    expect(slider).toHaveAttribute('data-dragging');

    fireEvent.pointerMove(slider, at(290));
    expect(offsetOf('/')).toBe('translateX(-10px)');
    fireEvent.pointerUp(slider, at(290));
    expect(slider).not.toHaveAttribute('data-dragging');
  });

  it('stay with the finger that swipes when a mouse is pressed and lifted meanwhile', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');
    const mouse = { ...at(100), pointerId: 9, pointerType: 'mouse', isPrimary: true };

    fireEvent.pointerDown(slider, { ...at(300), isPrimary: true });
    fireEvent.pointerMove(slider, at(250));
    fireEvent.pointerDown(slider, mouse);
    fireEvent.pointerMove(slider, { ...mouse, clientX: 20 });
    expect(offsetOf('/')).toBe('translateX(-50px)');
    fireEvent.pointerUp(slider, mouse);
    expect(slider).toHaveAttribute('data-dragging');

    fireEvent.pointerMove(slider, at(290));
    fireEvent.pointerUp(slider, at(290));
    expect(slider).not.toHaveAttribute('data-dragging');
    expect(offsetOf('/')).toBe('translateX(0px)');
    fireEvent.pointerMove(slider, { ...mouse, clientX: 20 });
    expect(offsetOf('/')).toBe('translateX(0px)');
  });

  it('stay where they are under a mouse that was released outside the row', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, { ...at(200), buttons: 0 });
    expect(slider).not.toHaveAttribute('data-dragging');
    fireEvent.pointerMove(slider, at(150));

    expect(offsetOf('/')).toBe('translateX(0px)');
  });

  it('stay shut when a tap on their row takes the focus from them', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    await tabInto('/');
    const slider = sliderOf('/');
    expect(offsetOf('/')).toBe('translateX(-176px)');

    fireEvent.pointerDown(slider, at(300));
    act(() => {
      (document.activeElement as HTMLElement).blur();
    });
    expect(offsetOf('/')).toBe('translateX(0px)');
    fireEvent.pointerUp(slider, at(300));

    expect(offsetOf('/')).toBe('translateX(0px)');
  });

  it('open on a quick flick left, however short', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(290));
    await advance(16);
    fireEvent.pointerMove(slider, at(270));
    await advance(16);
    fireEvent.pointerUp(slider, at(270));

    expect(offsetOf('/')).toBe('translateX(-176px)');
  });

  it('stay shut after a quick flick left that stops before letting go', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerMove(slider, at(290));
    await advance(16);
    fireEvent.pointerMove(slider, at(270));
    await advance(200);
    fireEvent.pointerUp(slider, at(270));

    expect(offsetOf('/')).toBe('translateX(0px)');
  });

  it('stay put on a press or a vertical scroll', async () => {
    serve([ofMira(1, '/data/originals/mira')]);
    await open();
    const slider = sliderOf('/');

    fireEvent.pointerDown(slider, at(300));
    fireEvent.pointerUp(slider, at(300));
    fireEvent.pointerDown(slider, at(300, 20));
    fireEvent.pointerMove(slider, at(295, 120));
    fireEvent.pointerUp(slider, at(295, 120));

    expect(offsetOf('/')).toBe('translateX(0px)');
  });
});

describe('disabling and enabling', () => {
  it('asks before disabling, with the count that stops showing', async () => {
    let disabled: string[] = [];
    serve([ofMira(2, '/data/originals/mira', { assetCount: 12_345 })]);
    server.use(
      disableStorageConfigAnswers((id) => {
        disabled = [...disabled, id];
        return replace(id, { isDisabled: true });
      }),
    );
    const { container } = await open();

    press('/', 'Disable');

    expect(dialog().getByRole('heading', { name: 'Disable /data/originals/mira?' })).toBeVisible();
    expect(
      dialog().getByText(
        '12,345 photos and videos stop showing to mira, and Anichron stops crawling /data/originals/mira. Enabling it again brings everything back.',
      ),
    ).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(dialog().getByRole('button', { name: 'Cancel' }));
    await settle();
    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(disabled).toEqual([]);

    press('/', 'Disable');
    fireEvent.click(dialog().getByRole('button', { name: 'Disable' }));
    await settle();

    expect(disabled).toEqual([configId(2)]);
    expect(personReads).toBe(1);
    expect(failure()).toBeEmptyDOMElement();
    expect(within(rowOf('/')).getByText('Disabled')).toBeVisible();
    expect(buttonsOf('/')).toEqual(['Enable', 'Remove']);
  });

  it('enables without asking', async () => {
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(enableStorageConfigAnswers((id) => replace(id, { isDisabled: false })));
    await open();
    expect(within(rowOf('/')).getByRole('button', { name: 'Enable' })).toHaveClass('bg-fg-muted');

    press('/', 'Enable');
    await settle();

    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(failure()).toBeEmptyDOMElement();
    expect(within(rowOf('/')).queryByText('Disabled')).toBeNull();
    expect(buttonsOf('/')).toEqual(['Disable', 'Remove']);
  });

  it('shows a disabled folder with running work as stopping, linked to that work, until it settles', async () => {
    serve([ofMira(2, '/data/originals/mira'), ofMira(3, '/data/originals/mira-b')]);
    server.use(
      disableStorageConfigAnswers((id) =>
        replace(id, { isDisabled: true, isStopping: true, stoppingItemId: stoppingItem }),
      ),
    );
    const { container } = await open();
    press('/mira', 'Disable');
    fireEvent.click(dialog().getByRole('button', { name: 'Disable' }));
    await settle();

    expect(buttonsOf('/mira')).toEqual([]);
    const link = within(rowOf('/mira')).getByRole('link', { name: 'Stopping…' });
    expect(link).toHaveAttribute('href', `/admin/work-items?item=${stoppingItem}`);
    expect(within(rowOf('/mira')).queryByText('Disabled')).toBeNull();
    fireEvent.pointerDown(sliderOf('/mira'), at(300));
    fireEvent.pointerMove(sliderOf('/mira'), at(100));
    expect(offsetOf('/mira')).toBe('translateX(0px)');
    fireEvent.pointerUp(sliderOf('/mira'), at(100));
    expect(offsetOf('/mira')).toBe('translateX(0px)');
    expect(await axeResults(container)).toHaveNoViolations();

    const before = reads;
    await advance(2000);
    await settle();
    expect(reads).toBe(before + 1);

    replace(configId(2), { isStopping: false, stoppingItemId: null });
    await advance(2000);
    await settle();
    expect(buttonsOf('/mira')).toEqual(['Enable', 'Remove']);

    const settled = reads;
    await advance(10_000);
    expect(reads).toBe(settled);
  });

  it('opens the stopping work in the Work queue, unfolding Running and up next past four', async () => {
    const running = workItem(9, { status: 'Running', kind: 'Crawl', id: stoppingItem });
    const items = [...[1, 2, 3, 4, 5].map((n) => workItem(n, { kind: 'TokenCleanup' })), running];
    serve([
      ofMira(2, '/data/originals/mira', {
        isDisabled: true,
        isStopping: true,
        stoppingItemId: stoppingItem,
      }),
    ]);
    server.use(
      workItemEvents().handler,
      workItemPages(inGroups({ items })),
      workItemCounts(countsOf(items)),
      workItemAnswers(() => running),
      workSchedulesAnswers([]),
    );
    await open();

    fireEvent.click(within(rowOf('/')).getByRole('link', { name: 'Stopping…' }));
    await screen.findByRole('heading', { level: 1, name: 'Work queue' });
    await settle();

    const active = within(screen.getByRole('region', { name: 'Running and up next' }));
    expect(active.getByRole('button', { name: 'Show fewer' })).toHaveAttribute(
      'aria-expanded',
      'true',
    );
    expect(screen.getByRole('list', { name: 'Running and up next' }).children).toHaveLength(6);
  });

  it('says when an action fails', async () => {
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(enableStorageConfigAnswers(() => problemResponse(500, 'internal')));
    await open();

    press('/', 'Enable');
    await settle();

    expect(failure()).toHaveTextContent('Something went wrong. Try again.');
  });

  it.each(motions)('settles on a changed failure under %s', async (_, motion) => {
    motion();
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(enableStorageConfigAnswers(() => problemResponse(500, 'internal')));
    const { container } = await open();

    press('/', 'Enable');
    await settle();
    server.use(enableStorageConfigAnswers(() => problemResponse(409, 'storage_config_stopping')));
    press('/', 'Enable');
    await settle();
    await advance(1000);

    expect(failure()).toHaveTextContent(
      /^This storage config is stopping\. Try again once its running work has ended\.$/,
    );
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says the folder is gone when another admin removed it, and drops it', async () => {
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(
      enableStorageConfigAnswers(() => {
        configs = [];
        return new Response(null, { status: 404 });
      }),
    );
    await open();

    press('/', 'Enable');
    await settle();

    expect(failure()).toHaveTextContent('That storage config is gone.');
    expect(band().getByText('Nothing here yet.')).toBeVisible();
  });
});

describe('removing', () => {
  it('asks first, with the count it forgets and that the files stay', async () => {
    let removed: string[] = [];
    serve([
      ofMira(2, '/data/originals/mira', { assetCount: 1 }),
      ofMira(3, '/data/originals/mira-b'),
    ]);
    server.use(
      removeStorageConfigAnswers((id) => {
        removed = [...removed, id];
        configs = configs.filter((config) => config.id !== id);
        return null;
      }),
    );
    const { container } = await open();

    press('/mira', 'Remove');

    expect(dialog().getByRole('heading', { name: 'Remove /data/originals/mira?' })).toBeVisible();
    expect(
      dialog().getByText(
        "Anichron forgets /data/originals/mira and 1 photo or video of mira's, with its stars, likes and hidden flags. The files in storage are not touched.",
      ),
    ).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(dialog().getByRole('button', { name: 'Remove' }));
    await settle();

    expect(removed).toEqual([configId(2)]);
    expect(paths()).toEqual(['/']);
    expect(root()).toBe('/data/originals/mira-b');
  });

  it('keeps its question while it closes, and removes once', async () => {
    let removed = 0;
    serve([ofMira(2, '/data/originals/mira')]);
    server.use(
      removeStorageConfigAnswers(() => {
        removed++;
        return null;
      }),
    );
    const exits = holdExits();
    await open();
    press('/', 'Remove');

    fireEvent.click(dialog().getByRole('button', { name: 'Remove' }));
    await settle();

    expect(dialog().getByRole('heading', { name: 'Remove /data/originals/mira?' })).toBeVisible();
    fireEvent.click(dialog().getByRole('button', { name: 'Remove' }));
    exits.finish();
    await settle();

    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(removed).toBe(1);
  });

  it.each(motions)('is gone once cancelled under %s', async (_, motion) => {
    motion();
    serve([ofMira(2, '/data/originals/mira')]);
    const { container } = await open();
    press('/', 'Remove');

    fireEvent.click(dialog().getByRole('button', { name: 'Cancel' }));
    await settle();

    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(paths()).toEqual(['/']);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows a removal waiting on running work as stopping, until it is gone', async () => {
    serve([ofMira(2, '/data/originals/mira')]);
    server.use(
      removeStorageConfigAnswers((id) =>
        replace(id, { isDisabled: true, isStopping: true, stoppingItemId: stoppingItem }),
      ),
    );
    await open();
    press('/', 'Remove');
    fireEvent.click(dialog().getByRole('button', { name: 'Remove' }));
    await settle();

    expect(within(rowOf('/')).getByRole('link', { name: 'Stopping…' })).toBeVisible();

    replace(configId(2), { stoppingItemId: null });
    await advance(2000);
    await settle();
    expect(within(rowOf('/')).queryByRole('link')).toBeNull();
    expect(within(rowOf('/')).getByText('Stopping…')).toBeVisible();

    configs = [];
    await advance(2000);
    await settle();
    expect(band().getByText('Nothing here yet.')).toBeVisible();
  });
});

describe('adding a folder', () => {
  const form = () => within(screen.getByRole('form', { name: 'Add folder' }));
  const pathField = () => form().getByRole('textbox', { name: 'Folder' });
  const addDialog = () => within(screen.getByRole('dialog', { name: 'Add folder' }));

  async function openForm() {
    fireEvent.click(band().getByRole('button', { name: 'Add folder' }));
    await settle();
  }

  it('adds a folder for the person, and closes', async () => {
    const sent: NewStorageConfig[] = [];
    serve([]);
    server.use(
      addStorageConfigAnswers((body) => {
        sent.push(body);
        const added = ofMira(5, body.rootPath);
        configs = [...configs, added];
        return added;
      }),
    );
    const { container } = await open();

    await openForm();
    expect(await axeResults(container)).toHaveNoViolations();
    await user().type(pathField(), '/data/originals/mira');
    fireEvent.click(addDialog().getByRole('button', { name: 'Add' }));
    await settle();

    expect(sent).toEqual([{ userId: mira.id, rootPath: '/data/originals/mira' }]);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(paths()).toEqual(['/']);
    expect(personReads).toBe(1);
  });

  it.each(motions)('is gone once cancelled under %s', async (_, motion) => {
    motion();
    serve([]);
    const { container } = await open();
    await openForm();

    fireEvent.click(addDialog().getByRole('button', { name: 'Cancel' }));
    await settle();

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(band().getByRole('button', { name: 'Add folder' })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('sends nothing on Enter once it closes', async () => {
    let sent = 0;
    serve([]);
    server.use(
      addStorageConfigAnswers(() => {
        sent++;
        return ofMira(5, '/data/originals/mira');
      }),
    );
    const exits = holdExits();
    await open();
    await openForm();
    await user().type(pathField(), '/data/originals/mira');

    fireEvent.click(addDialog().getByRole('button', { name: 'Cancel' }));
    await settle();
    expect(
      fireEvent.submit(
        form().getByRole('textbox', { name: 'Folder' }).closest('form') as HTMLFormElement,
      ),
    ).toBe(false);
    await settle();
    exits.finish();
    await settle();

    expect(sent).toBe(0);
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('opens empty again after a form that was left while closing', async () => {
    serve([]);
    const exits = holdExits();
    await open();
    await openForm();
    await user().type(pathField(), '/data/originals/mira');

    fireEvent.click(addDialog().getByRole('button', { name: 'Cancel' }));
    await settle();
    expect(pathField()).toHaveValue('/data/originals/mira');
    exits.finish();
    await settle();
    expect(screen.queryByRole('dialog')).toBeNull();

    await openForm();
    expect(pathField()).toHaveValue('');
  });

  it('closes on Cancel without sending', async () => {
    let sent = 0;
    serve([]);
    server.use(
      addStorageConfigAnswers(() => {
        sent++;
        return ofMira(5, '/x');
      }),
    );
    await open();
    await openForm();

    fireEvent.click(addDialog().getByRole('button', { name: 'Cancel' }));
    await settle();

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(sent).toBe(0);
  });

  it('asks for a folder before sending', async () => {
    let sent = 0;
    serve([]);
    server.use(
      addStorageConfigAnswers(() => {
        sent++;
        return ofMira(5, '/x');
      }),
    );
    const { container } = await open();
    await openForm();

    fireEvent.click(addDialog().getByRole('button', { name: 'Add' }));
    await settle();

    expect(sent).toBe(0);
    expect(pathField()).toHaveAccessibleDescription(
      expect.stringContaining('Fill in this field.') as string,
    );
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each([
    [422, 'path_invalid', 'Enter the absolute path of a folder inside the originals folder.'],
    [409, 'path_already_assigned', 'This folder already has a storage config.'],
    [
      409,
      'path_overlaps',
      "This folder lies inside another storage config's folder, or contains one.",
    ],
  ])('shows a %i %s on the folder, and stays open', async (status, code, message) => {
    serve([]);
    server.use(
      addStorageConfigAnswers(() =>
        HttpResponse.json(problem(status, code, { errors: { rootPath: [code] } }), {
          status,
          headers: { 'Content-Type': 'application/problem+json' },
        }),
      ),
    );
    const { container } = await open();
    await openForm();

    await user().type(pathField(), 'data');
    fireEvent.click(addDialog().getByRole('button', { name: 'Add' }));
    await settle();

    expect(pathField()).toHaveAccessibleDescription(expect.stringContaining(message) as string);
    expect(pathField()).toHaveValue('data');
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
