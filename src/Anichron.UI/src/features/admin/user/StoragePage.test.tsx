import { fireEvent, screen, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { beforeEach, describe, expect, it } from 'vitest';
import type { NewStorageConfig, StorageConfig } from '../../../api/storage-configs';
import { axeResults } from '../../../test/axe';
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
import {
  adminUser,
  userAnswer,
  userDetail,
  usersAnswer,
  viewingAdmin,
} from '../../../test/handlers/users';
import { renderApp } from '../../../test/render-app';
import { motions } from '../../../test/reduced-motion';
import { server } from '../../../test/server';
import { advance, user } from '../../../test/time';

const mira = adminUser({ id: '0199a1b2-c3d4-7e5f-8a9b-0000000000a1', username: 'mira' });
const alice = adminUser({ id: '0199a1b2-c3d4-7e5f-8a9b-0000000000a2', username: 'alice' });
const configId = (n: number) => `0199a1b2-c3d4-7e5f-8a9b-00000000c${String(n).padStart(3, '0')}`;
const stoppingItem = '0199a1b2-c3d4-7e5f-8a9b-000000000077';

const ofAlice = (n: number, rootPath: string, overrides: Partial<StorageConfig> = {}) =>
  storageConfig(configId(n), 'alice', rootPath, { ownerId: alice.id, ...overrides });
const ofMira = (n: number, rootPath: string, overrides: Partial<StorageConfig> = {}) =>
  storageConfig(configId(n), 'mira', rootPath, { ownerId: mira.id, ...overrides });

let configs: StorageConfig[];
let requestedOwners: (string | null)[];
let usersRequests: number;

function serve(initial: StorageConfig[]) {
  configs = initial;
  server.use(
    storageConfigsAnswers((userId) => {
      requestedOwners.push(userId);
      if (userId === null) return configs;
      if (![mira.id, alice.id].includes(userId)) return new Response(null, { status: 404 });
      return configs.filter((config) => config.ownerId === userId);
    }),
  );
}

function replace(id: string, change: Partial<StorageConfig>) {
  configs = configs.map((config) => (config.id === id ? { ...config, ...change } : config));
  return configs.find((config) => config.id === id) as StorageConfig;
}

beforeEach(() => {
  requestedOwners = [];
  usersRequests = 0;
  server.use(
    refreshSucceeds(adminSession),
    usersAnswer(
      () => [alice, mira],
      () => {
        usersRequests++;
      },
    ),
  );
});

const main = () => within(screen.getByRole('main'));
const group = (owner: string) => within(screen.getByRole('list', { name: owner }));
const rowOf = (path: string) => screen.getByText(path).closest('li') as HTMLElement;
const textsOf = (path: string) =>
  [...rowOf(path).querySelectorAll('span, a')].map((part) => part.textContent);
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

async function open(path = '/admin/storage') {
  const rendered = renderApp(path);
  await screen.findByRole('form', { name: 'Add a storage config' });
  await settle();
  return rendered;
}

describe('the storage screen', () => {
  it('is reached from the admin screen', async () => {
    serve([]);
    renderApp('/admin');

    fireEvent.click(await screen.findByRole('link', { name: 'Storage' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Storage' })).toBeVisible();
  });

  it('marks only Remove as dangerous', async () => {
    serve([
      ofMira(1, '/data/originals/mira'),
      ofMira(2, '/data/originals/mira-archive', { isDisabled: true }),
    ]);
    await open();

    const button = (path: string, name: string) =>
      within(rowOf(path)).getByRole('button', { name });
    expect(button('/data/originals/mira', 'Disable')).toHaveClass('text-accent');
    expect(button('/data/originals/mira-archive', 'Enable')).toHaveClass('text-accent');
    expect(button('/data/originals/mira', 'Remove')).toHaveClass('text-danger');
    expect(button('/data/originals/mira', 'Remove')).not.toHaveClass('text-accent');
  });

  it('lists every config by owner, with its count and whether a Worker crawls it', async () => {
    serve([
      ofAlice(1, '/data/originals/alice', { assetCount: 1 }),
      ofMira(2, '/data/originals/mira', { assetCount: 12_345 }),
      ofMira(3, '/data/originals/mira-archive', { isDisabled: true, served: false }),
      ofMira(4, '/data/originals/mira-new', { served: false }),
    ]);
    const { container } = await open();

    expect(requestedOwners).toEqual([null]);
    expect(
      main()
        .getAllByRole('heading', { level: 2 })
        .map((h) => h.textContent),
    ).toEqual(['alice', 'mira', 'Add a storage config']);
    expect(group('alice').getAllByRole('listitem')).toHaveLength(1);
    expect(group('mira').getAllByRole('listitem')).toHaveLength(3);
    expect(textsOf('/data/originals/alice')).toEqual(['/data/originals/alice', '1 photo or video']);
    expect(textsOf('/data/originals/mira')).toEqual([
      '/data/originals/mira',
      '12,345 photos and videos',
    ]);
    expect(textsOf('/data/originals/mira-archive')).toEqual([
      '/data/originals/mira-archive',
      'No photos or videos',
      'Disabled',
    ]);
    expect(textsOf('/data/originals/mira-new')).toEqual([
      '/data/originals/mira-new',
      'No photos or videos',
      'No Worker crawls this folder',
    ]);
    expect(buttonsOf('/data/originals/mira')).toEqual(['Disable', 'Remove']);
    expect(buttonsOf('/data/originals/mira-archive')).toEqual(['Enable', 'Remove']);
    expect(main().queryByText('No storage config')).toBeNull();
    expect(main().queryByText('That storage config is gone.')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('shows neither configs nor owners while they load', async () => {
    let release: () => void = () => undefined;
    const held = new Promise<void>((resolve) => {
      release = resolve;
    });
    server.use(
      storageConfigsAnswers(async () => {
        await held;
        return [ofMira(2, '/data/originals/mira')];
      }),
      usersAnswer(async () => {
        await held;
        return [mira];
      }),
    );
    renderApp('/admin/storage');
    await screen.findByRole('form', { name: 'Add a storage config' });
    await settle();

    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'true');
    expect(main().queryAllByRole('list')).toEqual([]);
    await user().click(main().getByRole('button', { name: /Owner$/ }));
    expect(screen.queryAllByRole('option')).toEqual([]);

    release();
    await settle();
    expect(main().getByText('/data/originals/mira')).toBeVisible();
  });

  it('goes back to the admin screen', async () => {
    serve([]);
    const { router } = await open();

    fireEvent.click(within(screen.getByRole('navigation')).getByRole('button', { name: 'Back' }));
    await settle();

    expect(router.state.location.pathname).toBe('/admin');
  });

  it("shows one user's configs from the address, with that owner locked in the form", async () => {
    serve([ofAlice(1, '/data/originals/alice'), ofMira(2, '/data/originals/mira')]);
    const { container } = await open(`/admin/storage?user=${mira.id}`);

    expect(requestedOwners).toEqual([mira.id]);
    expect(main().queryByText('/data/originals/alice')).toBeNull();
    expect(main().getByText('/data/originals/mira')).toBeVisible();
    const owner = main().getByRole('button', { name: /Owner$/ });
    expect(owner).toHaveTextContent('mira');
    expect(owner).toBeDisabled();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says so when the user has no storage config', async () => {
    serve([ofMira(2, '/data/originals/mira')]);
    await open(`/admin/storage?user=${alice.id}`);

    expect(main().getByText('No storage config')).toBeVisible();
  });

  it('says an unknown user is not found, and links back to every config', async () => {
    serve([ofMira(2, '/data/originals/mira')]);
    const { container } = renderApp('/admin/storage?user=0199a1b2-c3d4-7e5f-8a9b-0000000000ff');

    expect(await screen.findByText('There is no such user.')).toBeVisible();
    expect(main().queryByText('/data/originals/mira')).toBeNull();
    expect(screen.queryByRole('form', { name: 'Add a storage config' })).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();

    fireEvent.click(main().getByRole('link', { name: 'Show every storage config' }));
    expect(await main().findByText('/data/originals/mira')).toBeVisible();
    expect(main().queryByText('There is no such user.')).toBeNull();
  });

  it.each(['abc', '0199a1b2-c3d4-7e5f-8a9b-0000000000a1x', '123'])(
    'lists every config for an address user that is no id (%s)',
    async (address) => {
      serve([ofMira(2, '/data/originals/mira')]);
      await open(`/admin/storage?user=${address}`);

      expect(requestedOwners).toEqual([null]);
      expect(main().getByText('/data/originals/mira')).toBeVisible();
      expect(main().getByRole('button', { name: /Owner$/ })).toBeEnabled();
    },
  );

  it('fails to load, never not found, when the list of every config is missing', async () => {
    server.use(storageConfigsAnswers(() => new Response(null, { status: 404 })));
    const { container } = await open();
    await advance(10_000);

    expect(await main().findByText("Couldn't load the storage configs.")).toBeVisible();
    expect(main().queryByText('There is no such user.')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('offers a retry when the list fails to load', async () => {
    let fails = true;
    server.use(
      storageConfigsAnswers(() =>
        fails ? problemResponse(500, 'internal') : [ofMira(2, '/data/originals/mira')],
      ),
    );
    await open();
    await advance(10_000);

    expect(await main().findByText("Couldn't load the storage configs.")).toBeVisible();
    fails = false;
    fireEvent.click(main().getByRole('button', { name: 'Try again' }));

    expect(await main().findByText('/data/originals/mira')).toBeVisible();
    expect(main().queryByText("Couldn't load the storage configs.")).toBeNull();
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

    press('/data/originals/mira', 'Disable');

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

    press('/data/originals/mira', 'Disable');
    fireEvent.click(dialog().getByRole('button', { name: 'Disable' }));
    await settle();

    expect(disabled).toEqual([configId(2)]);
    expect(usersRequests).toBe(1);
    expect(textsOf('/data/originals/mira')).toContain('Disabled');
    expect(buttonsOf('/data/originals/mira')).toEqual(['Enable', 'Remove']);
  });

  it('enables without asking', async () => {
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(enableStorageConfigAnswers((id) => replace(id, { isDisabled: false })));
    await open();

    press('/data/originals/mira', 'Enable');
    await settle();

    expect(screen.queryByRole('alertdialog')).toBeNull();
    expect(textsOf('/data/originals/mira')).not.toContain('Disabled');
    expect(buttonsOf('/data/originals/mira')).toEqual(['Disable', 'Remove']);
  });

  it('shows a disabled config with running work as stopping, linked to that work, until it settles', async () => {
    serve([ofMira(2, '/data/originals/mira'), ofMira(3, '/data/originals/mira-b')]);
    server.use(
      disableStorageConfigAnswers((id) =>
        replace(id, { isDisabled: true, isStopping: true, stoppingItemId: stoppingItem }),
      ),
    );
    const { container } = await open();
    press('/data/originals/mira', 'Disable');
    fireEvent.click(dialog().getByRole('button', { name: 'Disable' }));
    await settle();

    expect(buttonsOf('/data/originals/mira')).toEqual([]);
    const link = within(rowOf('/data/originals/mira')).getByRole('link', { name: 'Stopping…' });
    expect(link).toHaveAttribute('href', `/admin/work-items?item=${stoppingItem}`);
    expect(textsOf('/data/originals/mira')).not.toContain('Disabled');
    expect(await axeResults(container)).toHaveNoViolations();

    const before = requestedOwners.length;
    await advance(2000);
    await settle();
    expect(requestedOwners.length).toBe(before + 1);

    replace(configId(2), { isStopping: false, stoppingItemId: null });
    await advance(2000);
    await settle();
    expect(buttonsOf('/data/originals/mira')).toEqual(['Enable', 'Remove']);

    const settled = requestedOwners.length;
    await advance(10_000);
    expect(requestedOwners.length).toBe(settled);
  });

  it('says when an action fails', async () => {
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(enableStorageConfigAnswers(() => problemResponse(500, 'internal')));
    await open();

    press('/data/originals/mira', 'Enable');
    await settle();

    expect(main().getByText('Something went wrong. Try again.').parentElement).toHaveAttribute(
      'role',
      'alert',
    );
  });

  it.each(motions)('settles on a changed failure under %s', async (_, motion) => {
    motion();
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(enableStorageConfigAnswers(() => problemResponse(500, 'internal')));
    const { container } = await open();

    press('/data/originals/mira', 'Enable');
    await settle();
    server.use(enableStorageConfigAnswers(() => problemResponse(409, 'storage_config_stopping')));
    press('/data/originals/mira', 'Enable');
    await settle();
    await advance(1000);

    expect(
      main().getByText(
        'This storage config is stopping. Try again once its running work has ended.',
      ).parentElement,
    ).toHaveAttribute('role', 'alert');
    expect(main().queryByText('Something went wrong. Try again.')).toBeNull();
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('says why when the config is still stopping', async () => {
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(enableStorageConfigAnswers(() => problemResponse(409, 'storage_config_stopping')));
    await open();

    press('/data/originals/mira', 'Enable');
    await settle();

    expect(
      main().getByText(
        'This storage config is stopping. Try again once its running work has ended.',
      ).parentElement,
    ).toHaveAttribute('role', 'alert');
  });

  it('says the config is gone when another admin removed it, and drops it', async () => {
    serve([ofMira(2, '/data/originals/mira', { isDisabled: true })]);
    server.use(
      enableStorageConfigAnswers(() => {
        configs = [];
        return new Response(null, { status: 404 });
      }),
    );
    await open();

    press('/data/originals/mira', 'Enable');
    await settle();

    expect(main().getByText('That storage config is gone.').parentElement).toHaveAttribute(
      'role',
      'alert',
    );
    expect(main().queryByText('/data/originals/mira')).toBeNull();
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

    press('/data/originals/mira', 'Remove');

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
    expect(main().queryByText('/data/originals/mira')).toBeNull();
    expect(main().getByText('/data/originals/mira-b')).toBeVisible();
  });

  it('shows a removal waiting on running work as stopping, until it is gone', async () => {
    serve([ofMira(2, '/data/originals/mira')]);
    server.use(
      removeStorageConfigAnswers((id) =>
        replace(id, { isDisabled: true, isStopping: true, stoppingItemId: stoppingItem }),
      ),
    );
    await open();
    press('/data/originals/mira', 'Remove');
    fireEvent.click(dialog().getByRole('button', { name: 'Remove' }));
    await settle();

    expect(
      within(rowOf('/data/originals/mira')).getByRole('link', { name: 'Stopping…' }),
    ).toBeVisible();

    replace(configId(2), { stoppingItemId: null });
    await advance(2000);
    await settle();
    expect(within(rowOf('/data/originals/mira')).queryByRole('link')).toBeNull();
    expect(textsOf('/data/originals/mira')).toContain('Stopping…');

    configs = [];
    await advance(2000);
    await settle();
    expect(main().queryByText('/data/originals/mira')).toBeNull();
  });
});

describe('adding', () => {
  const form = () => within(screen.getByRole('form', { name: 'Add a storage config' }));
  const pathField = () => form().getByRole('textbox', { name: 'Folder' });

  async function chooseOwner(name: string) {
    const u = user();
    await u.click(form().getByRole('button', { name: /Owner$/ }));
    await u.click(await within(await screen.findByRole('listbox')).findByRole('option', { name }));
  }

  it('adds a config for the chosen owner, and clears the folder', async () => {
    const sent: NewStorageConfig[] = [];
    serve([]);
    server.use(
      addStorageConfigAnswers((body) => {
        sent.push(body);
        const added = ofAlice(5, body.rootPath);
        configs = [...configs, added];
        return added;
      }),
    );
    const { container } = await open();
    expect(form().getByRole('button', { name: /Owner$/ })).toHaveTextContent('Choose an owner');
    expect(await axeResults(container)).toHaveNoViolations();

    await chooseOwner('alice');
    await user().type(pathField(), '/data/originals/alice');
    fireEvent.click(form().getByRole('button', { name: 'Add' }));
    await settle();

    expect(sent).toEqual([{ userId: alice.id, rootPath: '/data/originals/alice' }]);
    expect(usersRequests).toBe(1);
    expect(group('alice').getByText('/data/originals/alice')).toBeVisible();
    expect(pathField()).toHaveValue('');
  });

  it('adds for the user in the address', async () => {
    const sent: NewStorageConfig[] = [];
    serve([]);
    server.use(
      addStorageConfigAnswers((body) => {
        sent.push(body);
        return ofMira(5, body.rootPath);
      }),
    );
    await open(`/admin/storage?user=${mira.id}`);

    await user().type(pathField(), '/data/originals/mira');
    fireEvent.click(form().getByRole('button', { name: 'Add' }));
    await settle();

    expect(sent).toEqual([{ userId: mira.id, rootPath: '/data/originals/mira' }]);
  });

  it('asks for an owner and a folder before sending', async () => {
    let sent = 0;
    serve([]);
    server.use(
      addStorageConfigAnswers(() => {
        sent++;
        return ofMira(5, '/x');
      }),
    );
    const { container } = await open();

    fireEvent.click(form().getByRole('button', { name: 'Add' }));
    await settle();

    expect(sent).toBe(0);
    expect(form().getAllByText('Fill in this field.')).toHaveLength(2);
    expect(pathField()).toHaveAccessibleDescription(
      expect.stringContaining('Fill in this field.') as string,
    );
    const owner = form().getByRole('button', { name: /Owner$/ });
    expect(owner).toHaveAccessibleDescription('Fill in this field.');
    expect(owner).toHaveClass('border-danger');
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
  ])('shows a %i %s on the folder', async (status, code, message) => {
    serve([]);
    server.use(
      addStorageConfigAnswers(() =>
        HttpResponse.json(problem(status, code, { errors: { rootPath: [code] } }), {
          status,
          headers: { 'Content-Type': 'application/problem+json' },
        }),
      ),
    );
    const { container } = await open(`/admin/storage?user=${mira.id}`);

    await user().type(pathField(), 'data');
    fireEvent.click(form().getByRole('button', { name: 'Add' }));
    await settle();

    expect(pathField()).toHaveAccessibleDescription(expect.stringContaining(message) as string);
    expect(pathField()).toHaveValue('data');
    expect(await axeResults(container)).toHaveNoViolations();
  });

  it('offers a retry when the owners fail to load', async () => {
    let fails = true;
    serve([]);
    server.use(
      usersAnswer(() => (fails ? problemResponse(500, 'internal') : [viewingAdmin, alice, mira])),
    );
    await open();
    await advance(10_000);

    expect(await form().findByText("Couldn't load the users.")).toBeVisible();
    fails = false;
    fireEvent.click(form().getByRole('button', { name: 'Try again' }));
    await settle();

    expect(form().getByRole('button', { name: /Owner$/ })).toBeVisible();
  });
});

describe('the user screen', () => {
  it.each([
    ['another user', mira.id],
    ['the viewer', adminSession.user.id],
  ])("links %s's screen to their storage configs", async (_, id) => {
    serve([ofMira(2, '/data/originals/mira')]);
    server.use(userAnswer(() => userDetail({ id })));
    renderApp(`/admin/users/${id}`);

    const link = await screen.findByRole('link', { name: 'Storage configs' });
    expect(link).toHaveAttribute('href', `/admin/storage?user=${id}`);
  });
});
