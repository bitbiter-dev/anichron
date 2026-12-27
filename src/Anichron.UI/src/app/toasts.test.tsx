import { act, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { axeResults } from '../test/axe';
import { refreshSucceeds } from '../test/handlers/auth';
import { homeHeading } from '../test/home';
import { motions, reduceMotion } from '../test/reduced-motion';
import { renderApp } from '../test/render-app';
import { server } from '../test/server';
import { advance, user } from '../test/time';
import {
  collapseMilliseconds,
  frameMilliseconds,
  leavingMilliseconds,
  shrinkMilliseconds,
} from '../test/toasts';

const timeoutMilliseconds = 5000;

async function openHome() {
  server.use(refreshSucceeds());
  const rendered = renderApp('/');
  expect(await screen.findByRole('heading', homeHeading)).toBeVisible();
  const { toasts } = rendered.router.options.context;
  const undone = vi.fn();
  const show = (message: 'story.hidden' | 'hidden.unhidden') => {
    let key = '';
    act(() => {
      key = toasts.show({ message, action: { label: 'story.undo', onAction: undone } });
    });
    return key;
  };
  const showPlain = () => {
    act(() => {
      toasts.show({ message: 'story.notSaved' });
    });
  };
  return { ...rendered, toasts, undone, show, showPlain };
}

const toast = (text: string) => screen.queryByRole('alertdialog', { name: text });
const undo = (text: string) =>
  (toast(text) as HTMLElement).querySelector('button') as HTMLButtonElement;

function focusUndo(text: string) {
  const settings = screen.getByRole('link', { name: 'Settings' });
  act(() => {
    settings.focus();
    undo(text).focus();
  });
  return settings;
}

describe.each(motions)('a toast, under %s', (_, motion) => {
  it('is gone once its action closes it, and runs the action', async () => {
    motion();
    const { container, show, undone } = await openHome();
    show('story.hidden');

    await user().click(undo('Memory hidden'));
    await advance(leavingMilliseconds);

    expect(toast('Memory hidden')).toBeNull();
    expect(undone).toHaveBeenCalledOnce();
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
  });

  it('is gone once it times out', async () => {
    motion();
    const { container, show } = await openHome();
    show('story.hidden');

    await advance(timeoutMilliseconds + leavingMilliseconds);

    expect(toast('Memory hidden')).toBeNull();
    expect(await axeResults(container.ownerDocument.body)).toHaveNoViolations();
  });

  it('leaves the other toast in place', async () => {
    motion();
    const { show, showPlain } = await openHome();
    show('story.hidden');
    showPlain();

    await user().click(undo('Memory hidden'));
    await advance(leavingMilliseconds);

    expect(toast('Memory hidden')).toBeNull();
    expect(toast("Couldn't save")).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('gives way to a new one with an action, its own action never run', async () => {
    motion();
    const { show, undone } = await openHome();
    show('story.hidden');
    show('hidden.unhidden');
    await advance(leavingMilliseconds);

    expect(toast('Memory hidden')).toBeNull();
    expect(toast('Memory unhidden')).toBeVisible();
    expect(toast('Memory unhidden')).not.toHaveAttribute('data-leaving');
    expect(undone).not.toHaveBeenCalled();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('stays beside one without an action, whichever came first', async () => {
    motion();
    const { show, showPlain } = await openHome();
    showPlain();
    show('story.hidden');
    showPlain();
    await advance(leavingMilliseconds);

    expect(screen.getAllByRole('alertdialog', { name: "Couldn't save" })).toHaveLength(2);
    expect(toast('Memory hidden')).toBeVisible();
    for (const shown of screen.getAllByRole('alertdialog'))
      expect(shown).not.toHaveAttribute('data-leaving');
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('leaves keyboard focus elsewhere on the page when replaced', async () => {
    motion();
    const { show } = await openHome();
    show('story.hidden');
    const settings = screen.getByRole('link', { name: 'Settings' });
    act(() => {
      settings.focus();
    });
    await user().keyboard('{ArrowDown}');

    show('hidden.unhidden');
    await advance(leavingMilliseconds);

    expect(settings).toHaveFocus();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it.each([
    ['its action', undo],
    ['the toast itself', (text: string) => toast(text) as HTMLElement],
  ])('hands keyboard focus on %s to the toast that replaces it', async (__, focused) => {
    motion();
    const { show } = await openHome();
    show('story.hidden');
    act(() => {
      focused('Memory hidden').focus();
    });
    await user().keyboard('{ArrowDown}');

    show('hidden.unhidden');
    await advance(leavingMilliseconds);

    expect(toast('Memory unhidden')).toHaveFocus();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('runs its action once on a double press', async () => {
    motion();
    const { show, undone } = await openHome();
    show('story.hidden');

    await user().dblClick(undo('Memory hidden'));
    await advance(leavingMilliseconds);

    expect(undone).toHaveBeenCalledOnce();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('hands keyboard focus back to where it came from when its action closes it', async () => {
    motion();
    const { show } = await openHome();
    show('story.hidden');
    const before = focusUndo('Memory hidden');

    await user().keyboard('{Enter}');
    await advance(leavingMilliseconds);

    expect(before).toHaveFocus();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('hands keyboard focus to the toast left when its action closes it', async () => {
    motion();
    const { show, showPlain } = await openHome();
    show('story.hidden');
    showPlain();
    focusUndo('Memory hidden');

    await user().keyboard('{Enter}');
    await advance(leavingMilliseconds);

    expect(toast("Couldn't save")).toHaveFocus();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });
});

const card = (shell: HTMLElement) => shell.firstElementChild as HTMLElement;
const easing = (element: HTMLElement) =>
  element.style.getPropertyValue('animation-timing-function');

function measured(shell: HTMLElement) {
  Object.defineProperty(shell, 'offsetHeight', { value: 52, configurable: true });
  return shell;
}

describe('a toast leaving, under full motion', () => {
  it('shrinks, then gives up its space, and only then is gone', async () => {
    const { show } = await openHome();
    show('story.hidden');
    const shell = measured(toast('Memory hidden') as HTMLElement);

    await user().click(undo('Memory hidden'));

    expect(shell).toHaveAttribute('data-leaving');
    expect(await axeResults(document.body)).toHaveNoViolations();
    expect(card(shell)).toHaveStyle({ opacity: '1', transform: 'scale(1)' });
    expect(easing(card(shell))).toBe('cubic-bezier(0.4, 0, 1, 1)');
    expect(easing(shell)).toBe('cubic-bezier(0.2, 0, 0, 1)');

    await advance(shrinkMilliseconds);
    expect(card(shell)).toHaveStyle({ opacity: '0', transform: 'scale(0.6)' });
    expect(shell).toHaveStyle({ height: '52px' });

    await advance(collapseMilliseconds);
    expect(shell).toHaveStyle({ height: '0px' });
    expect(shell.style.paddingTop).toBe('0px');
    expect(card(shell)).toHaveStyle({ opacity: '0', transform: 'scale(0.6)' });
    expect(toast('Memory hidden')).toBe(shell);

    await advance(frameMilliseconds);
    expect(toast('Memory hidden')).toBeNull();
  });

  it('leaves the same way when it times out', async () => {
    const { show } = await openHome();
    show('story.hidden');

    await advance(timeoutMilliseconds);
    const shell = toast('Memory hidden') as HTMLElement;
    expect(shell).toHaveAttribute('data-leaving');

    await advance(leavingMilliseconds - 1);
    expect(toast('Memory hidden')).toBe(shell);
    await advance(1);
    expect(toast('Memory hidden')).toBeNull();
  });

  it('runs its action once when Enter is pressed again while it leaves', async () => {
    const { show, undone } = await openHome();
    show('story.hidden');
    focusUndo('Memory hidden');

    await user().keyboard('{Enter}');
    await user().keyboard('{Enter}');
    await advance(leavingMilliseconds);

    expect(undone).toHaveBeenCalledOnce();
    expect(toast('Memory hidden')).toBeNull();
  });

  it('is gone at once when every toast is cleared', async () => {
    const { show, toasts } = await openHome();
    show('story.hidden');
    await user().click(undo('Memory hidden'));

    act(() => {
      toasts.clear();
    });

    expect(toast('Memory hidden')).toBeNull();
    await advance(leavingMilliseconds);
    expect(toast('Memory hidden')).toBeNull();
  });
});

describe('a toast leaving, under reduced motion', () => {
  it('is gone at once when its action closes it', async () => {
    reduceMotion();
    const { show, undone } = await openHome();
    show('story.hidden');

    await user().click(undo('Memory hidden'));

    expect(toast('Memory hidden')).toBeNull();
    expect(undone).toHaveBeenCalledOnce();
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('is gone at once when it times out', async () => {
    reduceMotion();
    const { show } = await openHome();
    show('story.hidden');

    await advance(timeoutMilliseconds);

    expect(toast('Memory hidden')).toBeNull();
  });
});
