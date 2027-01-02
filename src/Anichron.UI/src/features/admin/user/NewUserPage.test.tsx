import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, onTestFinished, vi } from 'vitest';
import type { AdminUser, CreatedUser, NewUser } from '../../../api/admin/users';
import { axeResults } from '../../../test/axe';
import { browserBack, browserHistoryAt, unloadIsHeld } from '../../../test/browser-history';
import {
  adminSession,
  miraSession,
  problem,
  problemResponse,
  refreshSucceeds,
} from '../../../test/handlers/auth';
import {
  adminUser,
  userAnswer,
  userCreateAnswer,
  userDetail,
  usersAnswer,
  viewingAdmin,
} from '../../../test/handlers/users';
import { storageConfigsAnswers } from '../../../test/handlers/storage-configs';
import { workersAnswers } from '../../../test/handlers/work-items';
import { renderApp } from '../../../test/render-app';
import { motions } from '../../../test/reduced-motion';
import { server } from '../../../test/server';
import { advance, user } from '../../../test/time';

const temporaryPassword = 'Tq9xZ2mKp4wR7sVb';

const dora = {
  id: '0199a1b2-c3d4-7e5f-8a9b-00000000000d',
  username: 'dora',
  email: 'dora@example.com',
} as const;

const notFound = { name: 'Page not found' } as const;

beforeEach(() => {
  server.use(
    refreshSucceeds(adminSession),
    usersAnswer(() => [viewingAdmin]),
    storageConfigsAnswers([]),
    workersAnswers([]),
  );
});

const createButton = () => screen.getByRole('button', { name: 'Create' });
const adminSwitch = () => screen.getByRole('switch', { name: 'Admin' });
const dialog = () => screen.getByRole('dialog', { name: 'User created' });
const doneButton = () => within(dialog()).getByRole('button', { name: 'Done' });
const passwordField = () => within(dialog()).getByRole('textbox', { name: 'Temporary password' });
const announced = () => within(dialog()).getByRole('status');

async function titled(name: string) {
  const heading = await screen.findByRole('heading', { level: 1, name });
  expect(screen.getByRole('main')).toContainElement(heading);
}

function created(sent: NewUser[] = []) {
  return userCreateAnswer((body) => {
    sent.push(body);
    return { ...dora, isAdmin: body.isAdmin, temporaryPassword };
  });
}

function rejected(response: () => Response) {
  return userCreateAnswer(response);
}

function directory() {
  const users: AdminUser[] = [viewingAdmin];
  return [
    usersAnswer(() => [...users]),
    userCreateAnswer((body) => {
      const { isAdmin } = body;
      users.push(adminUser({ ...dora, isAdmin, storageConfigCount: 0 }));
      return { ...dora, isAdmin, temporaryPassword } satisfies CreatedUser;
    }),
    userAnswer(() => userDetail({ ...dora, storageConfigCount: 0 })),
  ];
}

async function openForm() {
  const rendered = renderApp('/admin/users/new');
  await titled('New user');
  return rendered;
}

async function fillIn(username: string, email: string) {
  const typing = user();
  await typing.type(screen.getByLabelText('Username'), username);
  await typing.type(screen.getByLabelText('Email'), email);
}

async function create(username = 'dora', email = 'dora@example.com') {
  await fillIn(username, email);
  await user().click(createButton());
}

const usernameNote = 'Usernames are stored in lowercase.';

async function fieldSays(label: string, description: string) {
  await waitFor(() => {
    expect(screen.getByLabelText(label)).toHaveAccessibleDescription(description);
  });
  expect(screen.getByLabelText(label)).toHaveAttribute('aria-invalid', 'true');
}

function withoutClipboard() {
  const clipboard = Object.getOwnPropertyDescriptor(navigator, 'clipboard');
  Object.defineProperty(navigator, 'clipboard', { value: undefined, configurable: true });
  onTestFinished(() => {
    if (clipboard) Object.defineProperty(navigator, 'clipboard', clipboard);
    else Reflect.deleteProperty(navigator, 'clipboard');
  });
}

describe('the hub', () => {
  it('offers Add a person, which opens the form', async () => {
    server.use(usersAnswer(() => [viewingAdmin]));
    const { container, router } = renderApp('/admin');
    const link = await screen.findByRole('link', { name: 'Add a person' });
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(link);

    await titled('New user');
    expect(router.state.location.pathname).toBe('/admin/users/new');
  });
});

describe('the create user form', () => {
  it('asks for a username, noting it is stored in lowercase, an email, and Admin, off', async () => {
    const { container } = await openForm();

    expect(screen.getByLabelText('Username')).toHaveAccessibleDescription(usernameNote);
    expect(screen.getByLabelText('Email')).toHaveValue('');
    expect(adminSwitch()).not.toBeChecked();
    expect(createButton()).toBeEnabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('returns to the hub from Back', async () => {
    server.use(usersAnswer(() => [viewingAdmin]));
    const { router } = await openForm();

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    expect(await screen.findByRole('list', { name: 'People' })).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin');
  });

  it('asks for both fields before sending anything', async () => {
    const sent: NewUser[] = [];
    server.use(created(sent));
    const { container } = await openForm();

    await user().click(createButton());

    await fieldSays('Username', `${usernameNote} Fill in this field.`);
    await fieldSays('Email', 'Fill in this field.');
    expect(await axeResults(container)).toHaveNoViolations();
    expect(sent).toEqual([]);
  });

  it('sends the username, the email and Admin off, with the session', async () => {
    const sent: NewUser[] = [];
    const bearers: (string | null)[] = [];
    server.use(
      userCreateAnswer(
        (body) => {
          sent.push(body);
          return { ...dora, isAdmin: false, temporaryPassword };
        },
        (bearer) => bearers.push(bearer),
      ),
    );
    await openForm();

    await create('Dora', 'dora@example.com');

    expect(await screen.findByRole('dialog', { name: 'User created' })).toBeVisible();
    expect(sent).toEqual([{ username: 'Dora', email: 'dora@example.com', isAdmin: false }]);
    expect(bearers).toEqual([`Bearer ${adminSession.accessToken}`]);
  });

  it('creates an admin when Admin is switched on, at once', async () => {
    const sent: NewUser[] = [];
    server.use(created(sent));
    await openForm();

    await user().click(adminSwitch());
    expect(adminSwitch()).toBeChecked();
    expect(screen.queryByRole('dialog')).toBeNull();
    await create();

    expect(await screen.findByRole('dialog', { name: 'User created' })).toBeVisible();
    expect(sent).toEqual([{ username: 'dora', email: 'dora@example.com', isAdmin: true }]);
    expect(dialog()).toHaveTextContent(/^User createddoraAdminTemporary password/);
  });

  it.each([
    [
      422,
      'invalid_username',
      'Username',
      `${usernameNote} Use only letters, digits, underscores and hyphens.`,
    ],
    [422, 'invalid_email', 'Email', 'Enter a valid email address.'],
    [409, 'username_taken', 'Username', `${usernameNote} This username is already taken.`],
    [409, 'email_taken', 'Email', 'An account with this email already exists.'],
  ])('shows a %i %s on its field', async (status, code, label, description) => {
    const field = label.toLowerCase();
    server.use(
      rejected(() =>
        HttpResponse.json(problem(status, code, { errors: { [field]: [code] } }), { status }),
      ),
    );
    const { container, router } = await openForm();

    await create();

    await fieldSays(label, description);
    const other = label === 'Username' ? 'Email' : 'Username';
    expect(screen.getByLabelText(other)).toHaveAttribute('aria-invalid', 'false');
    expect(within(screen.getByRole('main')).getByRole('alert')).toBeEmptyDOMElement();
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.pathname).toBe('/admin/users/new');
    expect(createButton()).toBeEnabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it.each([
    [500, 'a_code_from_the_future', 'Something went wrong. Try again.'],
    [503, 'service_unavailable', 'Anichron is temporarily unavailable. Try again shortly.'],
  ])('shows a %i %s above the form', async (status, code, message) => {
    server.use(rejected(() => problemResponse(status, code)));
    await openForm();

    await create();

    await waitFor(() => {
      expect(within(screen.getByRole('main')).getByRole('alert')).toHaveTextContent(message);
    });
    expect(screen.getByLabelText('Username')).toHaveAttribute('aria-invalid', 'false');
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'false');
    expect(createButton()).toBeEnabled();
  });

  it.each(motions)(
    'settles on the field errors, then the alert and countdown, under %s',
    async (_, motion) => {
      motion();
      server.use(rejected(() => problemResponse(429, 'rate_limited', { 'Retry-After': '2' })));
      const { container } = await openForm();

      await user().click(createButton());
      await fieldSays('Email', 'Fill in this field.');
      await create();
      await advance(1000);

      expect(screen.queryByText('Fill in this field.')).toBeNull();
      expect(within(screen.getByRole('main')).getByRole('alert')).toHaveTextContent(
        'Too many attempts from this device.',
      );
      expect(screen.getByText('You can try again in 1 second.')).toBeVisible();
      expect(await axeResults(container)).toHaveNoViolations();
    },
  );

  it('counts down a rate limit from Retry-After, then accepts a new attempt', async () => {
    server.use(rejected(() => problemResponse(429, 'rate_limited', { 'Retry-After': '2' })));
    const { container } = await openForm();

    await create();

    await waitFor(() => {
      expect(within(screen.getByRole('main')).getByRole('alert')).toHaveTextContent(
        'Too many attempts from this device.',
      );
    });
    expect(screen.getByText('You can try again in 2 seconds.')).toBeVisible();
    expect(createButton()).toBeDisabled();
    expect(await axeResults(container)).toHaveNoViolations();
    await advance(2000);
    expect(createButton()).toBeEnabled();
    server.use(created());
    await user().click(createButton());
    expect(await screen.findByRole('dialog', { name: 'User created' })).toBeVisible();
  });

  it('is not found for a user who is not an admin, and creates nothing', async () => {
    const sent: NewUser[] = [];
    server.use(refreshSucceeds(miraSession), created(sent));
    renderApp('/admin/users/new');

    expect(await screen.findByRole('heading', notFound)).toBeVisible();
    expect(screen.queryByRole('textbox')).toBeNull();
    expect(sent).toEqual([]);
  });
});

describe('the temporary password dialog', () => {
  it('names the user and shows the password once, in a field to select', async () => {
    server.use(created());
    const { container } = await openForm();

    await create();

    expect(await screen.findByRole('dialog', { name: 'User created' })).toHaveFocus();
    expect(dialog()).toHaveTextContent(/^User createddoraTemporary password/);
    expect(passwordField()).toHaveValue(temporaryPassword);
    expect(passwordField()).toHaveAttribute('readonly');
    expect(dialog()).toHaveTextContent(
      'This password is shown only once. They must choose their own password when they first sign in.',
    );
    expect(doneButton()).toBeEnabled();
    expect(announced()).toBeEmptyDOMElement();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('stays open on Escape and on a press outside it', async () => {
    server.use(created());
    await openForm();
    await create();
    await screen.findByRole('dialog', { name: 'User created' });

    await user().keyboard('{Escape}');
    await advance(500);
    await user().click(document.body);
    await advance(500);

    expect(dialog()).toBeVisible();
    expect(passwordField()).toHaveValue(temporaryPassword);
  });

  it('copies the password and says Copied', async () => {
    const clicking = user();
    const written = vi.spyOn(navigator.clipboard, 'writeText');
    server.use(created());
    await openForm();
    await create();
    await screen.findByRole('dialog', { name: 'User created' });

    await clicking.click(within(dialog()).getByRole('button', { name: 'Copy' }));

    expect(await within(dialog()).findByRole('button', { name: 'Copied' })).toBeVisible();
    expect(announced()).toHaveTextContent('Copied');
    expect(written.mock.calls).toEqual([[temporaryPassword]]);
  });

  it('says Copy failed when the browser refuses', async () => {
    const clicking = user();
    vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(new Error('denied'));
    server.use(created());
    const { container } = await openForm();
    await create();
    await screen.findByRole('dialog', { name: 'User created' });

    await clicking.click(within(dialog()).getByRole('button', { name: 'Copy' }));

    expect(await within(dialog()).findByRole('button', { name: 'Copy failed' })).toBeVisible();
    expect(announced()).toHaveTextContent('Copy failed');
    expect(dialog()).toBeVisible();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('offers no Copy when the browser has no clipboard', async () => {
    const typing = user();
    withoutClipboard();
    server.use(created());
    await openForm();
    await typing.type(screen.getByLabelText('Username'), 'dora');
    await typing.type(screen.getByLabelText('Email'), 'dora@example.com');
    await typing.click(createButton());

    await screen.findByRole('dialog', { name: 'User created' });

    expect(
      within(dialog())
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Done']);
    expect(passwordField()).toHaveValue(temporaryPassword);
  });

  it("opens the new user's detail screen from Done, whose Back returns to the hub with them", async () => {
    server.use(...directory());
    const { router } = renderApp('/admin');
    fireEvent.click(await screen.findByRole('link', { name: 'Add a person' }));
    await titled('New user');
    await create();
    await screen.findByRole('dialog', { name: 'User created' });

    await user().click(doneButton());

    await titled('dora');
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(router.state.location.pathname).toBe(`/admin/users/${dora.id}`);

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    const list = await screen.findByRole('list', { name: 'People' });
    await waitFor(() => {
      expect(within(list).getAllByRole('listitem')).toHaveLength(2);
    });
    expect(within(list).getAllByRole('link')[1]).toHaveAccessibleName('dora, No photos or videos');
    expect(router.state.location.pathname).toBe('/admin');
    expect(router.history.canGoBack()).toBe(false);
  });
});

describe('leaving the create user form', () => {
  async function openFromList() {
    server.use(...directory());
    const history = browserHistoryAt('/admin');
    const rendered = renderApp('/admin', { history });
    fireEvent.click(await screen.findByRole('link', { name: 'Add a person' }));
    await titled('New user');
    return rendered;
  }

  it('goes back and unloads freely before a user is created', async () => {
    await openFromList();

    expect(unloadIsHeld()).toBe(false);
    await browserBack();

    expect(await screen.findByRole('list', { name: 'People' })).toBeVisible();
    expect(window.location.pathname).toBe('/admin');
  });

  it('holds the browser back and asks before unloading while the password shows', async () => {
    const { router } = await openFromList();
    await create();
    await screen.findByRole('dialog', { name: 'User created' });

    await browserBack();

    expect(dialog()).toBeVisible();
    expect(router.state.location.pathname).toBe('/admin/users/new');
    expect(unloadIsHeld()).toBe(true);
  });

  it('lets Done through, after which the browser back returns to the hub', async () => {
    await openFromList();
    await create();
    await screen.findByRole('dialog', { name: 'User created' });

    await user().click(doneButton());
    await titled('dora');
    expect(unloadIsHeld()).toBe(false);

    await browserBack();

    expect(await screen.findByRole('list', { name: 'People' })).toBeVisible();
    expect(window.location.pathname).toBe('/admin');
  });
});
