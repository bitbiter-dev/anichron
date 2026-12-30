import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import type { RequestHandler } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  browserBack,
  browserForward,
  browserHistoryAt,
  browserTraversal,
} from '../test/browser-history';
import { refreshSucceeds } from '../test/handlers/auth';
import { hold } from '../test/handlers/flashbacks';
import { hiddenAnswers, hiddenMemory, setHiddenAnswers } from '../test/handlers/hidden';
import { purgeAnswers, removedMemory, softDeletedAnswers } from '../test/handlers/soft-deleted';
import { renderApp } from '../test/render-app';
import { selectRow, startSelecting } from '../test/selecting';
import { server } from '../test/server';
import { advance, user } from '../test/time';

const id = (n: number) => `0199a1b2-c3d4-7e5f-8a9b-${String(n).padStart(12, '0')}`;

interface Page {
  count: number;
  from?: number;
  next: string | null;
  total: number;
}

interface Selectable {
  path: string;
  title: string;
  stack: RegExp;
  question: 'dialog' | 'alertdialog';
  act: string;
  list: (answer: () => Page | Promise<Page>) => RequestHandler;
  sends: (until: Promise<void>) => RequestHandler;
}

const upTo = <Item,>(count: number, from = 1, item: (n: number) => Item) =>
  Array.from({ length: count }, (_, index) => item(index + from));

const screens: Selectable[] = [
  {
    path: '/hidden',
    title: 'Hidden memories',
    stack: /^Hidden, /,
    question: 'dialog',
    act: 'Unhide',
    list: (answer) =>
      hiddenAnswers(async () => {
        const { count, from, ...page } = await answer();
        return { ...page, items: upTo(count, from, (n) => hiddenMemory(id(n), new Date())) };
      }),
    sends: (until) => setHiddenAnswers([], ({ ids }) => until.then(() => ids)),
  },
  {
    path: '/removed',
    title: 'Removed memories',
    stack: /^Removed, /,
    question: 'alertdialog',
    act: 'Forget',
    list: (answer) =>
      softDeletedAnswers(async () => {
        const { count, from, ...page } = await answer();
        return {
          ...page,
          items: upTo(count, from, (n) => removedMemory(id(n), `IMG_${String(n)}.HEIC`)),
        };
      }),
    sends: (until) => purgeAnswers([], (ids) => until.then(() => ids)),
  },
];

const place = () => `${location.pathname}${location.search}`;
const cancel = () => within(selectRow()).getByRole('button', { name: 'Cancel' });
const returnButton = () =>
  within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' });
const tab = (name: string) => within(screen.getByRole('navigation')).getByRole('link', { name });
const boxes = () => screen.getAllByRole('checkbox');
const box = (n: number) => boxes()[n - 1] as HTMLElement;
const checked = () => boxes().filter((one) => one.getAttribute('aria-checked') === 'true');
const notSelecting = () => {
  expect(screen.queryByRole('checkbox')).toBeNull();
  expect(screen.getByRole('button', { name: 'Select' })).toBeVisible();
};

it('is none on a screen that selects nothing, which keeps its Account button', async () => {
  server.use(refreshSucceeds());
  renderApp('/settings?selecting=true');
  await screen.findByRole('heading', { level: 1, name: 'Settings' });

  const bar = within(screen.getByRole('navigation'));
  expect(bar.getByRole('button', { name: /^Account/ })).toBeVisible();
  expect(bar.queryByRole('button', { name: 'Back' })).toBeNull();
});

describe.each(screens)(
  'a selection in $path',
  ({ path, title, stack, question, act: action, list, sends }) => {
    const selectingPath = `${path}?selecting=true`;
    const heading = () => screen.findByRole('heading', { level: 1, name: title });
    const settings = () => screen.findByRole('heading', { level: 1, name: 'Settings' });
    const actionBar = () => screen.getByRole('button', { name: new RegExp(`^${action} \\d+$`) });
    const confirm = () => within(screen.getByRole(question)).getByRole('button', { name: action });

    beforeEach(() => {
      server.use(
        refreshSucceeds(),
        list(() => ({ count: 3, next: null, total: 3 })),
      );
    });

    afterEach(() => {
      Reflect.deleteProperty(document, 'elementFromPoint');
    });

    async function openFromSettings() {
      const history = browserHistoryAt('/');
      history.push('/settings');
      history.flush();
      renderApp('/settings', { history });
      await user().click(await screen.findByRole('link', { name: stack }));
      await heading();
      await screen.findByRole('button', { name: 'Select' });
      return history;
    }

    async function reloadedWhileSelecting() {
      const history = browserHistoryAt('/settings');
      const { unmount } = renderApp('/settings', { history });
      await user().click(await screen.findByRole('link', { name: stack }));
      await heading();
      await screen.findByRole('button', { name: 'Select' });
      await startSelecting();
      unmount();
      renderApp(selectingPath, { history });
      await browserTraversal();
      await screen.findByRole('button', { name: 'Select' });
      return history;
    }

    const ways: [string, () => Promise<void>][] = [
      ['a browser back', browserBack],
      ['the return button', () => user().click(returnButton())],
      ['Cancel', () => user().click(cancel())],
    ];

    it.each(ways)('ends with %s, on its screen, and a second back leaves it', async (_, end) => {
      const history = await openFromSettings();
      const { length } = window.history;
      await startSelecting();
      expect(place()).toBe(selectingPath);
      await user().click(box(1));

      await end();
      await browserTraversal();

      notSelecting();
      expect(place()).toBe(path);
      expect(history.location.state.__TSR_index).toBe(2);
      expect(window.history.length).toBe(length + 1);
      await browserBack();
      expect(await settings()).toBeVisible();
      expect(place()).toBe('/settings');
    });

    it('keeps the return button while it is on, which then leaves the screen on a second press', async () => {
      await openFromSettings();
      const button = returnButton();
      await startSelecting();
      expect(returnButton()).toBe(button);

      await user().click(button);
      await browserTraversal();
      notSelecting();
      await user().click(button);

      expect(await settings()).toBeVisible();
    });

    it.each([
      ['the return button', returnButton],
      ['Cancel', cancel],
    ])('goes back once when %s is pressed twice before the first lands', async (_, button) => {
      await openFromSettings();
      await startSelecting();
      const pressed = button();

      fireEvent.click(pressed);
      fireEvent.click(pressed);
      await browserTraversal();

      notSelecting();
      expect(place()).toBe(path);
    });

    it('keeps focus on the one button that starts and ends it', async () => {
      await openFromSettings();
      act(() => {
        screen.getByRole('button', { name: 'Select' }).focus();
      });

      await user().keyboard('{Enter}');
      expect(cancel()).toHaveFocus();
      await user().keyboard('{Enter}');
      await browserTraversal();

      expect(screen.getByRole('button', { name: 'Select' })).toHaveFocus();
    });

    it('leaves the history a tab leaves without it, for the tab below and for another', async () => {
      const history = await openFromSettings();
      await startSelecting();

      fireEvent.click(tab('Settings'));
      await browserTraversal();

      expect(await settings()).toBeVisible();
      expect(history.location.state.__TSR_index).toBe(1);
      await user().click(await screen.findByRole('link', { name: stack }));
      await heading();
      await screen.findByRole('button', { name: 'Select' });
      await startSelecting();
      fireEvent.click(tab('Today'));
      fireEvent.click(tab('Today'));
      await browserTraversal();
      expect(place()).toBe('/');
      expect(history.location.state.__TSR_index).toBe(2);
      await browserBack();
      expect(await settings()).toBeVisible();
    });

    it('is not shown by a link to it, which loses the parameter', async () => {
      const history = browserHistoryAt(selectingPath);
      const { length } = window.history;
      renderApp(selectingPath, { history });
      await screen.findByRole('button', { name: 'Select' });

      notSelecting();
      expect(place()).toBe(path);
      expect(window.history.length).toBe(length);
    });

    it('is gone after a reload, with the device going back to Settings at once', async () => {
      await reloadedWhileSelecting();

      notSelecting();
      expect(place()).toBe(path);
      await browserBack();
      expect(await settings()).toBeVisible();
      expect(place()).toBe('/settings');
    });

    it.each([
      ['the return button', () => fireEvent.click(returnButton())],
      ['a tab', () => fireEvent.click(tab('Settings'))],
    ])('is gone after a reload, with %s replacing the screen as without it', async (_, leave) => {
      const history = await reloadedWhileSelecting();

      leave();
      await browserTraversal();

      expect(await settings()).toBeVisible();
      expect(history.location.state.__TSR_index).toBe(1);
    });

    it('is on again on a browser forward, with nothing selected and nothing asked', async () => {
      await openFromSettings();
      await startSelecting();
      await user().click(box(1));
      await user().click(actionBar());
      expect(screen.getByRole(question)).toBeVisible();

      await browserBack();
      expect(screen.queryByRole(question)).toBeNull();
      notSelecting();
      await browserForward();

      expect(place()).toBe(selectingPath);
      expect(checked()).toEqual([]);
      expect(screen.queryByRole(question)).toBeNull();
      await user().click(cancel());
      await browserTraversal();
      notSelecting();
    });

    it('leaves the screen with one back after selecting twice', async () => {
      await openFromSettings();
      for (let time = 0; time < 2; time++) {
        await startSelecting();
        await user().click(cancel());
        await browserTraversal();
      }

      await browserBack();

      expect(await settings()).toBeVisible();
    });

    it('closes the question of Select all with it', async () => {
      server.use(list(() => ({ count: 2, next: 'more', total: 3 })));
      await openFromSettings();
      await startSelecting();
      await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));
      expect(screen.getByRole('dialog', { name: 'Select all 3?' })).toBeVisible();

      await browserBack();
      expect(screen.queryByRole('dialog')).toBeNull();
      await browserForward();

      expect(screen.queryByRole('dialog')).toBeNull();
    });

    it('paints nothing more once it ended under a drag', async () => {
      Object.defineProperty(document, 'elementFromPoint', {
        configurable: true,
        value: (_: number, y: number) => document.querySelector(`[data-index="${String(y)}"]`),
      });
      await openFromSettings();
      await startSelecting();
      const touch = { pointerId: 1, isPrimary: true, button: 0, pointerType: 'touch', clientY: 0 };
      fireEvent.pointerDown(box(1), { ...touch, clientX: 0 });
      fireEvent.pointerMove(document.body, { ...touch, clientX: 20 });

      await browserBack();
      fireEvent.pointerMove(document.body, { ...touch, clientX: 20, clientY: 2 });
      fireEvent.pointerUp(document.body, touch);
      await startSelecting();

      expect(checked()).toEqual([]);
    });

    describe('whose work is still being sent', () => {
      async function sending(count = 1) {
        const answer = hold();
        server.use(sends(answer.until));
        const history = await openFromSettings();
        await startSelecting();
        for (const one of boxes().slice(0, count)) await user().click(one);
        await user().click(actionBar());
        await user().click(confirm());
        return { history, answer };
      }

      async function sent(answer: ReturnType<typeof hold>) {
        answer.release();
        expect(
          await screen.findByText(/^(\d (memory|memories) unhidden|Forgot \d (memory|memories))$/),
        ).toBeVisible();
        await browserTraversal();
        await advance(1000);
      }

      it('ends once it is sent, going back to its screen', async () => {
        const { history, answer } = await sending();
        expect(place()).toBe(selectingPath);

        await sent(answer);

        notSelecting();
        expect(place()).toBe(path);
        expect(history.location.state.__TSR_index).toBe(2);
      });

      it('can be cancelled over the list it empties, during it and on a forward afterwards', async () => {
        const { answer } = await sending(3);
        expect(cancel()).toBeVisible();

        await sent(answer);
        expect(screen.queryByRole('button', { name: /^(Select|Cancel)$/ })).toBeNull();
        await browserForward();
        expect(
          within(selectRow())
            .getAllByRole('button')
            .map((button) => button.textContent),
        ).toEqual(['Cancel']);
        await user().click(cancel());
        await browserTraversal();

        expect(place()).toBe(path);
        expect(screen.queryByRole('button', { name: /^(Select|Cancel)$/ })).toBeNull();
      });

      it('goes nowhere when it was cancelled before', async () => {
        const { answer } = await sending();
        await user().click(cancel());
        await browserTraversal();

        await sent(answer);

        expect(place()).toBe(path);
        notSelecting();
      });

      it('leaves a later selection on', async () => {
        const { answer } = await sending();
        await user().click(cancel());
        await browserTraversal();
        await startSelecting();
        await user().click(boxes().at(-1) as HTMLElement);

        await sent(answer);

        expect(place()).toBe(selectingPath);
        expect(checked()).toHaveLength(1);
      });

      it('leaves it on when it ended and a forward brought it back', async () => {
        const { answer } = await sending();
        await browserBack();
        await browserForward();

        await sent(answer);

        expect(place()).toBe(selectingPath);
      });

      it('goes nowhere when the screen was left before', async () => {
        const { answer } = await sending();
        fireEvent.click(tab('Settings'));
        await browserTraversal();
        expect(await settings()).toBeVisible();

        await sent(answer);

        expect(place()).toBe('/settings');
      });
    });

    it.each([
      ['a browser back', browserBack],
      ['the return button', () => user().click(returnButton())],
    ])(
      'moves no scroll as it starts and ends with %s, while leaving the screen with it does',
      async (_, back) => {
        await openFromSettings();
        await browserTraversal();
        const scrollTo = vi.spyOn(window, 'scrollTo');

        await startSelecting();
        await browserTraversal();
        await back();
        await browserTraversal();
        notSelecting();
        expect(scrollTo).not.toHaveBeenCalled();

        await back();
        await settings();
        await waitFor(() => {
          expect(scrollTo).toHaveBeenCalled();
        });
      },
    );

    it('scrolls the screen a tab goes to while it is on', async () => {
      await openFromSettings();
      await startSelecting();
      await browserTraversal();
      const scrollTo = vi.spyOn(window, 'scrollTo');

      fireEvent.click(tab('Settings'));
      await browserTraversal();
      await settings();

      await waitFor(() => {
        expect(scrollTo).toHaveBeenCalled();
      });
    });

    it('moves no scroll when the session renews while it is on or after it ended', async () => {
      const history = browserHistoryAt(path);
      const { router } = renderApp(path, { history });
      await screen.findByRole('button', { name: 'Select' });
      await startSelecting();
      await browserTraversal();
      const scrollTo = vi.spyOn(window, 'scrollTo');

      await act(() => router.invalidate());
      await user().click(cancel());
      await browserTraversal();
      await act(() => router.invalidate());

      notSelecting();
      expect(scrollTo).not.toHaveBeenCalled();
    });

    it('selects nothing from a Select all that loads until after a back and a forward', async () => {
      const more = hold();
      let pages = 0;
      server.use(
        list(async () => {
          if (pages++ === 0) return { count: 2, next: 'more', total: 3 };
          await more.until;
          return { count: 1, from: 3, next: null, total: 3 };
        }),
      );
      await openFromSettings();
      await startSelecting();
      await user().click(within(selectRow()).getByRole('button', { name: 'Select all' }));
      await user().click(
        within(screen.getByRole('dialog')).getByRole('button', { name: /select/i }),
      );

      await browserBack();
      await browserForward();
      more.release();
      await browserTraversal();
      await waitFor(() => {
        expect(boxes()).toHaveLength(3);
      });

      expect(checked()).toEqual([]);
    });

    it('has its row between the title and the list, empty while the list loads', async () => {
      const answer = hold();
      server.use(
        list(async () => {
          await answer.until;
          return { count: 1, next: null, total: 1 };
        }),
      );
      renderApp(path);
      const title = await heading();
      const row = title.parentElement?.nextElementSibling as HTMLElement;
      expect(row).toBeEmptyDOMElement();

      answer.release();
      await screen.findByRole('button', { name: 'Select' });

      expect(selectRow()).toBe(row);
      expect(row).not.toHaveAttribute('data-selecting');
      await startSelecting();
      expect(selectRow()).toBe(row);
      expect(row).toHaveAttribute('data-selecting', 'true');
    });
  },
);
