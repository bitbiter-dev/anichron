import type { Page } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { admin, createAccount, mediaUser, signInPage } from './accounts';
import { boxOf } from './layout';
import { startingWith, text } from './locale';
import { expect, test } from './test';

const none = text('storage.assetCount', { count: 0 });

async function openPeople(page: Page) {
  await page.goto('/admin');
  const people = page.getByRole('region', { name: text('admin.people.title') });
  await expect(people.getByRole('listitem').first()).toBeVisible();
  const showAll = people.getByRole('button', { name: text('folded.showAll') });
  if (await showAll.isVisible()) await showAll.click();
  return people;
}

async function person(page: Page, username: string) {
  return (await openPeople(page)).getByRole('link', { name: startingWith(`${username}, `) });
}

async function nameOf(page: Page, username: string) {
  const name = await (await person(page, username)).getAttribute('aria-label');
  if (!name) throw new Error(`${username} has no name in People.`);
  return name;
}

test('a folder is added to a person, disabled, enabled and removed', async ({ page, request }) => {
  const account = await createAccount(request, { photos: false });
  const path = `/data/originals/${account.username}`;
  await signInPage(page, admin);
  const other = await nameOf(page, mediaUser.username);
  await page.goto(`/admin/users/${account.id}`);
  const storage = page.getByRole('region', { name: text('users.storage') });
  const row = storage.getByRole('listitem');

  await storage.getByRole('button', { name: text('storage.add.title') }).click();
  const form = page.getByRole('dialog', { name: text('storage.add.title') });
  await form.getByRole('textbox', { name: text('storage.add.path') }).fill(path);
  await form.getByRole('button', { name: text('storage.add.submit'), exact: true }).click();
  await expect(form).toHaveCount(0);
  await expect(storage).toContainText(path);
  await expect(row).toContainText(`/${none}`);
  await expectAccessible(page);

  const swipe = async () => {
    await expect(action('remove')).not.toBeInViewport();
    const { x, y, width, height } = await boxOf(row);
    await page.mouse.move(x + width - 20, y + height / 2);
    await page.mouse.down();
    await page.mouse.move(x + 20, y + height / 2, { steps: 10 });
    await page.mouse.up();
    await expect(action('remove')).toBeInViewport({ ratio: 1 });
  };
  const action = (name: 'disable' | 'enable' | 'remove') =>
    row.getByRole('button', { name: text(`storage.actions.${name}`) });
  const confirm = async (name: 'disable' | 'remove') => {
    const question = page.getByRole('alertdialog', {
      name: text(`storage.confirm.${name}.title`, { path }),
    });
    await question.getByRole('button', { name: text(`storage.confirm.${name}.action`) }).click();
    await expect(question).toHaveCount(0);
  };

  await swipe();
  const band = await boxOf(row);
  for (const name of ['disable', 'remove'] as const) {
    const button = await boxOf(action(name));
    expect(button.y).toBeCloseTo(band.y, 0);
    expect(button.height).toBeCloseTo(band.height, 0);
  }
  await action('disable').click();
  await confirm('disable');
  await expect(row).toContainText(text('storage.marks.disabled'), { timeout: 15_000 });

  await swipe();
  await action('enable').click();
  await expect(row).toContainText(none);

  await swipe();
  await action('remove').click();
  await confirm('remove');
  await expect(row).toHaveCount(0, { timeout: 15_000 });
  await page.reload();
  await expect(storage).toContainText(text('library.empty'));
  expect(await nameOf(page, mediaUser.username)).toBe(other);
});

test('a person is added, made an admin and a user again, and deleted', async ({ page }) => {
  const username = `added-${crypto.randomUUID().slice(0, 8)}`;
  await signInPage(page, admin);
  const people = await openPeople(page);
  const other = await nameOf(page, mediaUser.username);
  await people.getByRole('link', { name: text('admin.people.add') }).click();
  await page.getByLabel(text('users.username')).fill(username);
  await page.getByLabel(text('users.email')).fill(`${username}@example.com`);
  await page.getByRole('button', { name: text('users.new.submit') }).click();
  const created = page.getByRole('dialog', { name: text('users.created') });
  await expect(created.getByLabel(text('temporaryPassword.label'))).not.toHaveValue('');
  await created.getByRole('button', { name: text('temporaryPassword.done') }).click();
  await expect(page.getByRole('heading', { level: 1, name: username })).toBeVisible();

  const role = page.getByRole('switch', { name: text('users.admin') });
  const flipRole = () => page.locator('label').filter({ has: role }).click();
  await flipRole();
  await expect(role).toBeChecked();
  await expect(await person(page, username)).toHaveAccessibleName(
    startingWith(`${username}, ${text('users.admin')}, `),
  );

  await (await person(page, username)).click();
  await flipRole();
  const demotion = page.getByRole('dialog', {
    name: text('users.confirm.isAdmin.title', { name: username }),
  });
  await demotion.getByRole('button', { name: text('users.confirm.isAdmin.action') }).click();
  await expect(role).not.toBeChecked();
  await expect(await person(page, username)).not.toHaveAccessibleName(
    startingWith(`${username}, ${text('users.admin')}, `),
  );

  await (await person(page, username)).click();
  await page.getByRole('button', { name: text('users.delete') }).click();
  await page
    .getByRole('alertdialog', { name: text('users.confirm.delete.title', { name: username }) })
    .getByRole('button', { name: text('users.confirm.delete.action'), exact: true })
    .click();
  await expect(page).toHaveURL('/admin');
  await expect(await person(page, username)).toHaveCount(0);
  expect(await nameOf(page, mediaUser.username)).toBe(other);
});
