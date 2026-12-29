import { fireEvent, screen, within } from '@testing-library/react';
import { act } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { openAccount } from '../test/account';
import { axeResults } from '../test/axe';
import { refreshSucceeds } from '../test/handlers/auth';
import { hiddenAnswers } from '../test/handlers/hidden';
import { renderApp } from '../test/render-app';
import { server } from '../test/server';
import { homeHeading } from '../test/home';

const signedIn = homeHeading;

async function openHome() {
  server.use(refreshSucceeds());
  const rendered = renderApp('/');
  expect(await screen.findByRole('heading', signedIn)).toBeVisible();
  return rendered;
}

describe('the bottom bar', () => {
  it('leads from Home to Today and Settings, with Today marked as the current page', async () => {
    const { container } = await openHome();

    expect(tabPill()).not.toHaveAttribute('data-hidden');
    const bar = within(screen.getByRole('navigation'));
    expect(bar.getAllByRole('link').map((link) => link.getAttribute('aria-label'))).toEqual([
      'Today',
      'Settings',
    ]);
    expect(bar.getAllByRole('link').map((link) => link.textContent)).toEqual(['', '']);
    expect(bar.getByRole('link', { name: 'Today' })).toHaveAttribute('href', '/');
    expect(bar.getByRole('link', { name: 'Today' })).toHaveAttribute('aria-current', 'page');
    expect(bar.getByRole('link', { name: 'Settings' })).toHaveAttribute('href', '/settings');
    expect(bar.getByRole('link', { name: 'Settings' })).not.toHaveAttribute('aria-current');
    expect(await axeResults(container)).toHaveNoViolations();
  });
});

async function openSettings(router: ReturnType<typeof renderApp>['router']) {
  fireEvent.click(screen.getByRole('link', { name: 'Settings' }));
  expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
  expect(router.state.location.pathname).toBe('/settings');
}

function pageHeight(height: number) {
  Object.defineProperty(document.documentElement, 'scrollHeight', {
    value: height,
    configurable: true,
  });
}

function scrollTo(y: number) {
  act(() => {
    Object.defineProperty(window, 'scrollY', { value: y, configurable: true });
    fireEvent.scroll(window);
  });
}

const bar = () => screen.getByRole('navigation');

function barTakes(height: number) {
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (
    this: HTMLElement,
  ) {
    return this.tagName === 'NAV'
      ? new DOMRect(0, innerHeight - height, 320, 52)
      : new DOMRect(0, 0, 0, 0);
  });
}

describe('the tab pill while scrolling', () => {
  beforeEach(() => {
    pageHeight(3000);
    barTakes(64);
  });

  it('stays for a scroll down of up to 8 px, and hides past it', async () => {
    await openHome();

    scrollTo(5);
    scrollTo(8);
    expect(tabPill()).not.toHaveAttribute('data-hidden');

    scrollTo(9);
    expect(tabPill()).toHaveAttribute('data-hidden');
  });

  it('stays hidden while the page keeps scrolling down, or stays where it is', async () => {
    await openHome();

    scrollTo(100);
    scrollTo(102);
    scrollTo(102);
    expect(tabPill()).toHaveAttribute('data-hidden');
  });

  it('comes back on any scroll up, and hides again past 8 px down from there', async () => {
    await openHome();
    scrollTo(500);

    scrollTo(499);
    expect(tabPill()).not.toHaveAttribute('data-hidden');

    scrollTo(507);
    expect(tabPill()).not.toHaveAttribute('data-hidden');
    scrollTo(508);
    expect(tabPill()).toHaveAttribute('data-hidden');
  });

  it('shows at the top, even after bouncing past it', async () => {
    await openHome();
    scrollTo(-30);
    scrollTo(-10);
    scrollTo(0);
    expect(tabPill()).not.toHaveAttribute('data-hidden');

    scrollTo(500);
    scrollTo(0);
    expect(tabPill()).not.toHaveAttribute('data-hidden');
  });

  it('stays hidden while the page bounces back from past its bottom', async () => {
    await openHome();

    scrollTo(2232);
    scrollTo(2260);
    scrollTo(2240);
    expect(tabPill()).toHaveAttribute('data-hidden');
  });

  it('stays on a page too short to scroll', async () => {
    pageHeight(768);
    await openHome();

    scrollTo(40);
    expect(tabPill()).not.toHaveAttribute('data-hidden');
  });

  it('stays on a page that scrolls by less than the height the bar takes up', async () => {
    pageHeight(768 + 63);
    await openHome();

    scrollTo(63);
    expect(tabPill()).not.toHaveAttribute('data-hidden');
  });

  it('hides on a page that scrolls by just the height the bar takes up', async () => {
    pageHeight(768 + 64);
    await openHome();

    scrollTo(64);
    expect(tabPill()).toHaveAttribute('data-hidden');
  });

  it('stays on a desktop screen, however long the page', async () => {
    vi.spyOn(window, 'matchMedia').mockImplementation(
      (media) =>
        ({
          matches: media === '(min-width: 64rem)',
          media,
          addEventListener: () => undefined,
          removeEventListener: () => undefined,
        }) as unknown as MediaQueryList,
    );
    await openHome();

    scrollTo(500);
    expect(tabPill()).not.toHaveAttribute('data-hidden');
  });

  it('leaves the account button and the return button where they are', async () => {
    const { router } = await openHome();
    await openSettings(router);
    scrollTo(500);
    expect(tabPill()).toHaveAttribute('data-hidden');
    const account = within(bar()).getByRole('button', { name: 'Account' });
    expect(account.closest('[data-hidden]')).toBeNull();

    scrollTo(0);
    await openChangePassword(router);
    scrollTo(500);
    expect(tabPill()).toHaveAttribute('data-hidden');
    const back = within(bar()).getByRole('button', { name: 'Back' });
    expect(back.closest('[data-hidden]')).toBeNull();
  });

  it('reappears when keyboard focus enters it', async () => {
    await openHome();
    scrollTo(500);

    act(() => {
      act(() => {
        screen.getByRole('link', { name: 'Today' }).focus();
      });
    });
    expect(tabPill()).not.toHaveAttribute('data-hidden');

    scrollTo(505);
    expect(tabPill()).not.toHaveAttribute('data-hidden');
    scrollTo(509);
    expect(tabPill()).toHaveAttribute('data-hidden');
  });

  it('counts from where Home was left scrolled', async () => {
    scrollTo(300);
    await openHome();

    scrollTo(308);
    expect(tabPill()).not.toHaveAttribute('data-hidden');
    scrollTo(309);
    expect(tabPill()).toHaveAttribute('data-hidden');
  });
});

describe('Settings', () => {
  it('has no top bar, its title as the page heading, and the bottom bar with the account button', async () => {
    const { router, container } = await openHome();

    await openSettings(router);

    expect(screen.queryByRole('banner')).toBeNull();
    expect(screen.getByRole('heading', { level: 1, name: 'Settings' })).toBeInTheDocument();
    expect(within(bar()).getByRole('link', { name: 'Settings' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    expect(within(bar()).getByRole('link', { name: 'Today' })).not.toHaveAttribute('aria-current');
    const account = within(bar()).getByRole('button', { name: 'Account' });
    expect(account).toBeVisible();
    expect(tabPill()).not.toContainElement(account);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('leads back to Home through the bottom bar', async () => {
    const { router } = await openHome();
    await openSettings(router);

    fireEvent.click(within(bar()).getByRole('link', { name: 'Today' }));

    expect(await screen.findByRole('heading', signedIn)).toBeVisible();
    expect(router.state.location.pathname).toBe('/');
  });
});

async function openChangePassword(router: ReturnType<typeof renderApp>['router']) {
  await openSettings(router);
  fireEvent.click(openAccount().getByRole('link', { name: 'Change password' }));
  expect(await screen.findByRole('heading', { level: 1, name: 'Change password' })).toBeVisible();
}

describe('the top bar', () => {
  it('is in the page colour at rest, turning to glass once content scrolls under it', async () => {
    const { router, container } = await openHome();
    await openChangePassword(router);
    const banner = () => screen.getByRole('banner');
    expect(banner()).toHaveTextContent('Change password');
    expect(banner()).not.toHaveAttribute('data-scrolled');

    scrollTo(1);
    expect(banner()).toHaveAttribute('data-scrolled');

    scrollTo(0);
    expect(banner()).not.toHaveAttribute('data-scrolled');

    scrollTo(-20);
    expect(banner()).not.toHaveAttribute('data-scrolled');
    expect(await axeResults(container)).toHaveNoViolations();
  });
});

function tabPill() {
  return within(bar()).getByTestId('tab-pill');
}

describe('the return button', () => {
  const returnButton = () => within(bar()).getByRole('button', { name: 'Back' });

  it('sits at the end of the bottom bar on a screen with a parent, with no back control in the top bar', async () => {
    const { router, container } = await openHome();
    await openChangePassword(router);

    expect(bar().lastElementChild).toContainElement(returnButton());
    expect(tabPill()).not.toContainElement(returnButton());
    expect(within(screen.getByRole('banner')).queryByRole('button')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('is missing from a screen without a parent, where the slot holds what the screen declares', async () => {
    const { router } = await openHome();
    expect(within(bar()).queryByRole('button')).toBeNull();
    expect(bar()).not.toHaveAttribute('data-slot');

    await openSettings(router);
    expect(
      within(bar())
        .getAllByRole('button')
        .map((button) => button.getAttribute('aria-label')),
    ).toEqual(['Account']);
  });

  it('takes the slot on a list with a parent', async () => {
    const { router } = await openHome();
    await openSettings(router);
    server.use(hiddenAnswers(() => ({ items: [], next: null })));

    fireEvent.click(screen.getByRole('link', { name: /^Hidden/ }));

    expect(await within(bar()).findByRole('button', { name: 'Back' })).toBeVisible();
    expect(within(bar()).queryByRole('button', { name: 'Account' })).toBeNull();
    expect(bar()).toHaveAttribute('data-slot');
  });

  it('goes back in history when the previous entry is the parent', async () => {
    const { router } = await openHome();
    await openChangePassword(router);
    const index = router.state.location.state.__TSR_index;

    fireEvent.click(returnButton());

    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeVisible();
    expect(router.state.location.state.__TSR_index).toBe(index - 1);
  });
});
