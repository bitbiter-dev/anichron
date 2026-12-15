import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { AdminUser, AdminUserDetail, UserChange } from '../../../api/users';
import { axeResults } from '../../../test/axe';
import {
  adminSession,
  miraSession,
  problemResponse,
  refreshSucceeds,
} from '../../../test/handlers/auth';
import {
  adminUser,
  userChangeAnswer,
  userDeleteAnswer,
  userAnswer,
  userResetAnswer,
  userDetail,
  usersAnswer,
  viewingAdmin,
} from '../../../test/handlers/users';
import { renderApp } from '../../../test/render-app';
import { server } from '../../../test/server';
import { advance, user } from '../../../test/time';

const cleo = userDetail({
  id: '0199a1b2-c3d4-7e5f-8a9b-00000000000c',
  username: 'cleo',
  email: 'cleo@example.com',
  storageConfigCount: 2,
  assetCount: 12_345,
});

const dora = userDetail({
  id: '0199a1b2-c3d4-7e5f-8a9b-00000000000d',
  username: 'dora',
  email: 'dora@example.com',
  isAdmin: true,
  isDisabled: true,
  assetCount: 1,
});

const notFound = { name: 'Page not found' } as const;

beforeEach(() => {
  server.use(refreshSucceeds(adminSession));
});

const banner = () => within(screen.getByRole('banner'));

async function titled(name: string) {
  const heading = await screen.findByRole('heading', { level: 1, name });
  expect(screen.getByRole('banner')).toContainElement(heading);
}

function details() {
  return within(screen.getByRole('main'))
    .getAllByRole('term')
    .map((term) => [term.textContent, term.nextElementSibling?.textContent]);
}

function only(detail: AdminUserDetail) {
  return userAnswer((id) =>
    id === detail.id ? detail : HttpResponse.json({ status: 404 }, { status: 404 }),
  );
}

describe("a user's detail screen", () => {
  it("shows the user's name as its title, and their username, email, storage and photos and videos", async () => {
    server.use(only(cleo));
    const { container } = renderApp(`/admin/users/${cleo.id}`);

    await titled('cleo');
    expect(details()).toEqual([
      ['Username', 'cleo'],
      ['Email', 'cleo@example.com'],
      ['Storage', '2 storage configs'],
      ['Photos and videos', '12,345'],
    ]);
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it("asks for the user with the session's token", async () => {
    const tokens: (string | null)[] = [];
    server.use(
      userAnswer(
        () => cleo,
        (token) => tokens.push(token),
      ),
    );
    renderApp(`/admin/users/${cleo.id}`);

    await titled('cleo');
    expect(tokens).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('says No storage config, and counts nothing as 0', async () => {
    const empty = userDetail({ storageConfigCount: 0, assetCount: 0 });
    server.use(only(empty));
    renderApp(`/admin/users/${empty.id}`);

    await titled('mira');
    expect(details().slice(2)).toEqual([
      ['Storage', 'No storage config'],
      ['Photos and videos', '0'],
    ]);
  });

  it('opens from its row in the users list, and Back returns to the list', async () => {
    server.use(
      usersAnswer(() => [viewingAdmin, adminUser({ ...cleo })]),
      only(cleo),
    );
    const { router } = renderApp('/admin/users');
    const list = await screen.findByRole('list', { name: 'Users' });

    fireEvent.click(within(list).getByRole('link', { name: /^cleo/ }));

    await titled('cleo');
    expect(router.state.location.pathname).toBe(`/admin/users/${cleo.id}`);

    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('list', { name: 'Users' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users');
  });

  it("never shows one user's details on another's screen", async () => {
    const answers: ((user: AdminUserDetail) => void)[] = [];
    server.use(
      usersAnswer(() => [viewingAdmin, adminUser({ ...cleo }), adminUser({ ...dora })]),
      userAnswer((id) => (id === cleo.id ? cleo : new Promise((resolve) => answers.push(resolve)))),
    );
    renderApp('/admin/users');
    const list = async () => within(await screen.findByRole('list', { name: 'Users' }));
    fireEvent.click((await list()).getByRole('link', { name: /^cleo/ }));
    await titled('cleo');
    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));

    fireEvent.click((await list()).getByRole('link', { name: /^dora/ }));

    await titled('User');
    await waitFor(() => {
      expect(answers).toHaveLength(1);
    });
    expect(screen.queryByText('cleo@example.com')).toBeNull();
    act(() => {
      answers[0]?.(dora);
    });
    await titled('dora');
  });

  it("opens the viewer's own detail screen from their row", async () => {
    const own = userDetail({ ...viewingAdmin, assetCount: 3 });
    server.use(
      usersAnswer(() => [viewingAdmin]),
      only(own),
    );
    const { router } = renderApp('/admin/users');
    const list = await screen.findByRole('list', { name: 'Users' });

    fireEvent.click(within(list).getByRole('link', { name: /^alice/ }));

    await titled('alice');
    expect(router.state.location.pathname).toBe(`/admin/users/${viewingAdmin.id}`);
    expect(details()).toContainEqual(['Photos and videos', '3']);
  });

  it('returns to the users list from Back when it was opened directly', async () => {
    server.use(
      only(cleo),
      usersAnswer(() => [viewingAdmin]),
    );
    const { router } = renderApp(`/admin/users/${cleo.id}`);
    await titled('cleo');

    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('list', { name: 'Users' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users');
  });

  it('is titled User and busy while the user loads', async () => {
    const answers: ((user: AdminUserDetail) => void)[] = [];
    server.use(userAnswer(() => new Promise((resolve) => answers.push(resolve))));
    const { container } = renderApp(`/admin/users/${cleo.id}`);
    await screen.findByRole('main');
    for (let step = 0; answers.length === 0; step++) {
      if (step === 100) throw new Error('the user was never asked for.');
      await advance(0);
    }

    expect(banner().getByRole('heading', { level: 1, name: 'User' })).toBeVisible();
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'true');
    expect(await axeResults(container)).toHaveNoViolations();
    act(() => {
      answers[0]?.(cleo);
    });
    await titled('cleo');
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'false');
  });

  it('offers Try again when the user cannot load', async () => {
    let fails = true;
    server.use(
      userAnswer(() => (fails ? HttpResponse.json({ status: 500 }, { status: 500 }) : cleo)),
    );
    const { container } = renderApp(`/admin/users/${cleo.id}`);
    await advance(10_000);

    expect(await screen.findByText("Couldn't load the user.")).toBeVisible();
    expect(banner().getByRole('heading', { level: 1, name: 'User' })).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
    fails = false;
    await user().click(screen.getByRole('button', { name: 'Try again' }));
    await titled('cleo');
    expect(screen.queryByText("Couldn't load the user.")).toBeNull();
  });

  it('says so when the server cannot be reached', async () => {
    server.use(userAnswer(() => problemResponse(503, 'service_unavailable')));
    renderApp(`/admin/users/${cleo.id}`);
    await advance(10_000);

    expect(await screen.findByText("Can't reach Anichron. Check your connection.")).toBeVisible();
  });

  it('says an unknown user is not found, and links back to every user', async () => {
    server.use(only(cleo));
    const { container, router } = renderApp('/admin/users/0199a1b2-c3d4-7e5f-8a9b-0000000000ff');

    const main = within(await screen.findByRole('main'));
    expect(await main.findByRole('heading', { level: 2, ...notFound })).toBeVisible();
    expect(main.getByText('There is no such user.')).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(main.getByRole('link', { name: 'Show every user' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Users' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users');
  });

  it('is not found for a user who is not an admin, and asks the server nothing', async () => {
    let asked = 0;
    server.use(
      refreshSucceeds(miraSession),
      userAnswer(
        () => cleo,
        () => asked++,
      ),
    );
    renderApp(`/admin/users/${cleo.id}`);

    expect(await screen.findByRole('heading', notFound)).toBeVisible();
    expect(asked).toBe(0);
  });
});

const adminSwitch = () => screen.getByRole('switch', { name: 'Admin' });
const disabledSwitch = () => screen.getByRole('switch', { name: 'Disabled' });
const deleteButton = () => screen.getByRole('button', { name: 'Delete user' });
const inlineError = () => within(screen.getByRole('main')).getByRole('alert');

function savedFrom(detail: AdminUserDetail, change: UserChange) {
  return adminUser({
    ...detail,
    isAdmin: change.isAdmin ?? detail.isAdmin,
    isDisabled: change.isDisabled ?? detail.isDisabled,
  });
}

function saved(changes: UserChange[], detail: AdminUserDetail) {
  return userChangeAnswer((_id, change) => {
    changes.push(change);
    return savedFrom(detail, change);
  });
}

function failing(response: () => Response) {
  return userChangeAnswer(response);
}

function deleted(ids: string[]) {
  return userDeleteAnswer((id) => {
    ids.push(id);
    return undefined;
  });
}

async function shownGone() {
  const main = within(await screen.findByRole('main'));
  expect(await main.findByRole('heading', { level: 2, ...notFound })).toBeVisible();
  expect(main.getByText('There is no such user.')).toBeVisible();
  expect(main.getByRole('link', { name: 'Show every user' })).toHaveAttribute(
    'href',
    '/admin/users',
  );
}

async function opened(detail: AdminUserDetail) {
  const rendered = renderApp(`/admin/users/${detail.id}`);
  await titled(detail.username);
  return rendered;
}

describe("a user's switches", () => {
  it('grants admin at once, sending only that field', async () => {
    const changes: UserChange[] = [];
    server.use(only(cleo), saved(changes, cleo));
    const { container } = await opened(cleo);
    expect(adminSwitch()).not.toBeChecked();
    expect(disabledSwitch()).not.toBeChecked();
    expect(await axeResults(container)).toHaveNoViolations();

    await user().click(adminSwitch());

    await waitFor(() => {
      expect(adminSwitch()).toBeChecked();
    });
    expect(changes).toEqual([{ isAdmin: true }]);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(inlineError()).toBeEmptyDOMElement();
    await titled('cleo');
    expect(details()).toEqual([
      ['Username', 'cleo'],
      ['Email', 'cleo@example.com'],
      ['Storage', '2 storage configs'],
      ['Photos and videos', '12,345'],
    ]);
  });

  it('re-enables an account at once', async () => {
    const changes: UserChange[] = [];
    server.use(only(dora), saved(changes, dora));
    await opened(dora);
    expect(disabledSwitch()).toBeChecked();

    await user().click(disabledSwitch());

    await waitFor(() => {
      expect(disabledSwitch()).not.toBeChecked();
    });
    expect(changes).toEqual([{ isDisabled: false }]);
    expect(adminSwitch()).toBeChecked();
  });

  it('asks before removing admin, and removes it once confirmed', async () => {
    const changes: UserChange[] = [];
    server.use(only(dora), saved(changes, dora));
    await opened(dora);

    await user().click(adminSwitch());

    const dialog = screen.getByRole('dialog', { name: 'Remove admin from dora?' });
    expect(dialog).toHaveTextContent('dora can no longer manage users or the server.');
    expect(changes).toEqual([]);
    expect(await axeResults(document.body)).toHaveNoViolations();

    await user().click(within(dialog).getByRole('button', { name: 'Remove admin' }));

    await waitFor(() => {
      expect(adminSwitch()).not.toBeChecked();
    });
    expect(changes).toEqual([{ isAdmin: false }]);
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('warns before disabling that the user can no longer sign in and every session ends', async () => {
    const changes: UserChange[] = [];
    server.use(only(cleo), saved(changes, cleo));
    await opened(cleo);

    await user().click(disabledSwitch());

    const dialog = screen.getByRole('dialog', { name: 'Disable cleo?' });
    expect(dialog).toHaveTextContent(
      'cleo can no longer sign in, and every session they have ends.',
    );
    expect(await axeResults(document.body)).toHaveNoViolations();

    await user().click(within(dialog).getByRole('button', { name: 'Disable' }));

    await waitFor(() => {
      expect(disabledSwitch()).toBeChecked();
    });
    expect(changes).toEqual([{ isDisabled: true }]);
  });

  it('changes nothing when the confirmation is cancelled', async () => {
    const changes: UserChange[] = [];
    const enabled = { ...dora, isDisabled: false };
    server.use(only(enabled), saved(changes, enabled));
    await opened(enabled);

    await user().click(adminSwitch());
    await user().click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    await user().click(disabledSwitch());
    await user().keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(adminSwitch()).toBeChecked();
    expect(disabledSwitch()).not.toBeChecked();
    expect(changes).toEqual([]);
  });

  it('holds both switches while a change saves', async () => {
    const answers: ((user: AdminUser) => void)[] = [];
    server.use(
      only(cleo),
      userChangeAnswer(() => new Promise((resolve) => answers.push(resolve))),
    );
    await opened(cleo);

    await user().click(adminSwitch());

    await waitFor(() => {
      expect(answers).toHaveLength(1);
    });
    expect(adminSwitch()).toBeDisabled();
    expect(disabledSwitch()).toBeDisabled();
    expect(adminSwitch()).not.toBeChecked();
    act(() => {
      answers[0]?.(savedFrom(cleo, { isAdmin: true }));
    });
    await waitFor(() => {
      expect(adminSwitch()).toBeChecked();
    });
    expect(adminSwitch()).toBeEnabled();
    expect(disabledSwitch()).toBeEnabled();
  });

  it.each([
    [500, 'internal', 'Something went wrong. Try again.'],
    [403, 'cannot_modify_self', 'Something went wrong. Try again.'],
    [429, 'rate_limited', 'Too many attempts from this device.'],
    [503, 'service_unavailable', 'Anichron is temporarily unavailable. Try again shortly.'],
  ])('keeps the switch where it was and says so on a %i', async (status, code, message) => {
    server.use(
      only(cleo),
      failing(() => problemResponse(status, code)),
    );
    const { container } = await opened(cleo);

    await user().click(adminSwitch());

    await waitFor(() => {
      expect(inlineError()).toHaveTextContent(message);
    });
    expect(adminSwitch()).not.toBeChecked();
    expect(adminSwitch()).toBeEnabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('clears the error once a change saves', async () => {
    let fails = true;
    server.use(
      only(cleo),
      userChangeAnswer((_id, change) =>
        fails ? problemResponse(500, 'internal') : savedFrom(cleo, change),
      ),
    );
    await opened(cleo);
    await user().click(adminSwitch());
    await waitFor(() => {
      expect(inlineError()).not.toBeEmptyDOMElement();
    });

    fails = false;
    await user().click(adminSwitch());

    await waitFor(() => {
      expect(adminSwitch()).toBeChecked();
    });
    expect(inlineError()).toBeEmptyDOMElement();
  });

  it('says the user is gone, and links back to every user', async () => {
    server.use(
      only(cleo),
      failing(() => HttpResponse.json({ status: 404 }, { status: 404 })),
    );
    await opened(cleo);

    await user().click(adminSwitch());

    await shownGone();
  });

  it('keeps the list and the detail in step', async () => {
    const lists: ((users: AdminUser[]) => void)[] = [];
    let listed = false;
    server.use(
      usersAnswer(() => {
        if (listed) return new Promise((resolve) => lists.push(resolve));
        listed = true;
        return [viewingAdmin, adminUser({ ...cleo })];
      }),
      only(cleo),
      saved([], cleo),
    );
    renderApp('/admin/users');
    fireEvent.click(
      within(await screen.findByRole('list', { name: 'Users' })).getByRole('link', {
        name: /^cleo/,
      }),
    );
    await titled('cleo');

    await user().click(adminSwitch());
    await waitFor(() => {
      expect(adminSwitch()).toBeChecked();
    });
    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));

    const list = await screen.findByRole('list', { name: 'Users' });
    expect(within(list).getByRole('link', { name: /^cleo/ })).toHaveTextContent(/Admin/);
    expect(within(list).getByRole('link', { name: /^alice/ })).toHaveTextContent(/Admin/);
    await waitFor(() => {
      expect(lists).toHaveLength(1);
    });
    act(() => {
      lists[0]?.([viewingAdmin, savedFrom(cleo, { isAdmin: true })]);
    });
  });
});

describe('deleting a user', () => {
  it('names the user, counts their photos and videos and leaves the NAS alone', async () => {
    server.use(only(cleo));
    await opened(cleo);

    await user().click(deleteButton());

    const dialog = screen.getByRole('alertdialog', { name: 'Delete cleo?' });
    expect(dialog).toHaveTextContent(
      "Anichron forgets cleo's account, storage configs and 12,345 photos and videos, with their stars, likes and hidden flags. The files on the NAS are not touched.",
    );
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it.each([
    [
      dora,
      "Anichron forgets dora's account, storage configs and 1 photo or video, with its stars, likes and hidden flags. The files on the NAS are not touched.",
    ],
    [
      userDetail({ username: 'mira', assetCount: 0 }),
      "Anichron forgets mira's account and storage configs. It knows no photos or videos of theirs. The files on the NAS are not touched.",
    ],
  ])('counts %#', async (detail, body) => {
    server.use(only(detail));
    await opened(detail);

    await user().click(deleteButton());

    expect(screen.getByRole('alertdialog')).toHaveTextContent(body);
  });

  it('returns to the users list without the user once confirmed', async () => {
    const ids: string[] = [];
    const lists: ((users: AdminUser[]) => void)[] = [];
    let listed = false;
    server.use(
      usersAnswer(() => {
        if (listed) return new Promise((resolve) => lists.push(resolve));
        listed = true;
        return [viewingAdmin, adminUser({ ...cleo })];
      }),
      only(cleo),
      deleted(ids),
    );
    const { router } = renderApp('/admin/users');
    fireEvent.click(
      within(await screen.findByRole('list', { name: 'Users' })).getByRole('link', {
        name: /^cleo/,
      }),
    );
    await titled('cleo');

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }),
    );

    const list = await screen.findByRole('list', { name: 'Users' });
    expect(router.state.location.pathname).toBe('/admin/users');
    expect(ids).toEqual([cleo.id]);
    expect(
      within(list)
        .getAllByRole('link')
        .map((link) => link.textContent),
    ).toEqual([expect.stringMatching(/^alice/)]);
    await waitFor(() => {
      expect(lists).toHaveLength(1);
    });
    act(() => {
      lists[0]?.([viewingAdmin]);
    });
  });

  it('returns to the users list when the screen was opened directly', async () => {
    server.use(
      only(cleo),
      deleted([]),
      usersAnswer(() => [viewingAdmin]),
    );
    const { router } = await opened(cleo);

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }),
    );

    expect(await screen.findByRole('list', { name: 'Users' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users');
  });

  it('holds the switches and Delete while the deletion runs', async () => {
    const answers: ((failure: Response | undefined) => void)[] = [];
    server.use(
      only(cleo),
      userDeleteAnswer(() => new Promise((resolve) => answers.push(resolve))),
      usersAnswer(() => [viewingAdmin]),
    );
    await opened(cleo);

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }),
    );

    await waitFor(() => {
      expect(answers).toHaveLength(1);
    });
    expect(adminSwitch()).toBeDisabled();
    expect(disabledSwitch()).toBeDisabled();
    expect(deleteButton()).toBeDisabled();
    act(() => {
      answers[0]?.(undefined);
    });
    expect(await screen.findByRole('list', { name: 'Users' })).toBeVisible();
  });

  it('deletes nothing when cancelled', async () => {
    const ids: string[] = [];
    server.use(only(cleo), deleted(ids));
    await opened(cleo);

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancel' }),
    );

    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(ids).toEqual([]);
  });

  it('says the user is already gone, and links back to every user', async () => {
    server.use(
      only(cleo),
      userDeleteAnswer(() => HttpResponse.json({ status: 404 }, { status: 404 })),
    );
    await opened(cleo);

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }),
    );

    await shownGone();
  });

  it('stays on the screen and says so when the deletion fails, until a change saves', async () => {
    server.use(
      only(cleo),
      userDeleteAnswer(() => problemResponse(503, 'service_unavailable')),
      saved([], cleo),
    );
    await opened(cleo);

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }),
    );

    await waitFor(() => {
      expect(inlineError()).toHaveTextContent(
        'Anichron is temporarily unavailable. Try again shortly.',
      );
    });
    await user().click(adminSwitch());
    await waitFor(() => {
      expect(adminSwitch()).toBeChecked();
    });
    expect(inlineError()).toBeEmptyDOMElement();
  });

  it('says work still runs when the deletion is refused, and rereads the user', async () => {
    let refused = false;
    server.use(
      userAnswer((id) =>
        id === cleo.id
          ? { ...cleo, storageConfigCount: refused ? 0 : cleo.storageConfigCount }
          : HttpResponse.json({ status: 404 }, { status: 404 }),
      ),
      userDeleteAnswer(() => {
        refused = true;
        return problemResponse(409, 'user_work_running');
      }),
    );
    const { container } = await opened(cleo);
    expect(details()).toContainEqual(['Storage', '2 storage configs']);

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }),
    );

    await waitFor(() => {
      expect(inlineError()).toHaveTextContent(
        "Work is still running on this user's storage, so they can't be deleted yet. Their storage configs are now disabled. Try again once the work has ended.",
      );
    });
    await waitFor(() => {
      expect(details()).toContainEqual(['Storage', 'No storage config']);
    });
    expect(screen.getByRole('heading', { level: 1, name: 'cleo' })).toBeInTheDocument();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows the latest failure', async () => {
    server.use(
      only(cleo),
      failing(() => problemResponse(503, 'service_unavailable')),
      userDeleteAnswer(() => problemResponse(500, 'internal')),
    );
    await opened(cleo);
    await user().click(adminSwitch());
    await waitFor(() => {
      expect(inlineError()).not.toBeEmptyDOMElement();
    });

    await user().click(deleteButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }),
    );

    await waitFor(() => {
      expect(inlineError()).toHaveTextContent('Something went wrong. Try again.');
    });
  });
});

const resetButton = () => screen.getByRole('button', { name: 'Reset password' });
const temporaryPassword = 'meteor-dragon-slash';
const resultDialog = () => screen.getByRole('dialog', { name: 'Password reset' });

function reset(ids: string[]) {
  return userResetAnswer((id) => {
    ids.push(id);
    return { temporaryPassword };
  });
}

async function confirmReset() {
  await user().click(resetButton());
  await user().click(
    within(screen.getByRole('alertdialog', { name: /^Reset/ })).getByRole('button', {
      name: 'Reset password',
    }),
  );
}

describe("resetting a user's password", () => {
  it('asks first, naming the user and saying what the reset ends', async () => {
    const ids: string[] = [];
    server.use(only(cleo), reset(ids));
    await opened(cleo);

    await user().click(resetButton());

    const dialog = screen.getByRole('alertdialog', { name: "Reset cleo's password?" });
    expect(dialog).toHaveTextContent(
      "cleo's current password stops working, and they are signed out on every device.",
    );
    expect(ids).toEqual([]);
    expect(await axeResults(document.body)).toHaveNoViolations();
  });

  it('shows the temporary password once confirmed, and Done stays on the screen', async () => {
    const ids: string[] = [];
    server.use(only(cleo), reset(ids));
    const { router } = await opened(cleo);

    await confirmReset();

    const dialog = await screen.findByRole('dialog', { name: 'Password reset' });
    expect(ids).toEqual([cleo.id]);
    expect(within(dialog).getByLabelText('Temporary password')).toHaveValue(temporaryPassword);
    expect(dialog).toHaveTextContent('cleo');
    expect(dialog).toHaveTextContent(
      'This password is shown only once. cleo chooses their own password the next time they sign in.',
    );
    expect(within(dialog).getByRole('button', { name: 'Copy' })).toBeVisible();
    expect(await axeResults(document.body)).toHaveNoViolations();

    await user().keyboard('{Escape}');
    expect(resultDialog()).toBeVisible();

    await user().click(within(resultDialog()).getByRole('button', { name: 'Done' }));

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.pathname).toBe(`/admin/users/${cleo.id}`);
    await titled('cleo');
    expect(resetButton()).toBeEnabled();
    expect(inlineError()).toBeEmptyDOMElement();
  });

  it('copies the temporary password', async () => {
    const clicking = user();
    const written = vi.spyOn(navigator.clipboard, 'writeText');
    server.use(only(cleo), reset([]));
    await opened(cleo);
    await confirmReset();
    await screen.findByRole('dialog', { name: 'Password reset' });

    await clicking.click(within(resultDialog()).getByRole('button', { name: 'Copy' }));

    expect(await within(resultDialog()).findByRole('button', { name: 'Copied' })).toBeVisible();
    expect(written.mock.calls).toEqual([[temporaryPassword]]);
  });

  it('resets nothing when cancelled', async () => {
    const ids: string[] = [];
    server.use(only(cleo), reset(ids));
    const { container } = await opened(cleo);

    await user().click(resetButton());
    await user().click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancel' }),
    );

    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(ids).toEqual([]);
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('holds the switches, Reset password and Delete while the reset runs', async () => {
    const answers: ((answer: { temporaryPassword: string }) => void)[] = [];
    server.use(
      only(cleo),
      userResetAnswer(() => new Promise((resolve) => answers.push(resolve))),
    );
    await opened(cleo);

    await confirmReset();

    await waitFor(() => {
      expect(answers).toHaveLength(1);
    });
    expect(adminSwitch()).toBeDisabled();
    expect(disabledSwitch()).toBeDisabled();
    expect(resetButton()).toBeDisabled();
    expect(deleteButton()).toBeDisabled();
    act(() => {
      answers[0]?.({ temporaryPassword });
    });
    expect(await screen.findByRole('dialog', { name: 'Password reset' })).toBeVisible();
  });

  it('says the user is already gone, and links back to every user', async () => {
    server.use(
      only(cleo),
      userResetAnswer(() => HttpResponse.json({ status: 404 }, { status: 404 })),
    );
    const { container } = await opened(cleo);

    await confirmReset();

    await shownGone();
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says so and shows no password when the reset fails, until a change saves', async () => {
    server.use(
      only(cleo),
      userResetAnswer(() => problemResponse(503, 'service_unavailable')),
      saved([], cleo),
    );
    const { container } = await opened(cleo);

    await confirmReset();

    await waitFor(() => {
      expect(inlineError()).toHaveTextContent(
        'Anichron is temporarily unavailable. Try again shortly.',
      );
    });
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
    await user().click(adminSwitch());
    await waitFor(() => {
      expect(adminSwitch()).toBeChecked();
    });
    expect(inlineError()).toBeEmptyDOMElement();
  });

  it('clears an earlier failure once the reset succeeds', async () => {
    server.use(
      only(cleo),
      failing(() => problemResponse(503, 'service_unavailable')),
      reset([]),
    );
    await opened(cleo);
    await user().click(adminSwitch());
    await waitFor(() => {
      expect(inlineError()).not.toBeEmptyDOMElement();
    });

    await confirmReset();

    await screen.findByRole('dialog', { name: 'Password reset' });
    await user().click(within(resultDialog()).getByRole('button', { name: 'Done' }));
    expect(inlineError()).toBeEmptyDOMElement();
  });
});

describe("the viewer's own detail screen", () => {
  it('has no switches, no Reset password and no Delete', async () => {
    const own = userDetail({ ...viewingAdmin });
    server.use(only(own));
    const { container } = await opened(own);

    expect(screen.queryByRole('switch')).toBeNull();
    expect(screen.queryByRole('button', { name: 'Delete user' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Reset password' })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });
});
