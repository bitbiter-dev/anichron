import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { request, type FullConfig } from '@playwright/test';
import { admin, changePassword, createUser, hideUser, mediaUser, signIn } from './accounts';
import { waitForIngestion, type Expectations, type Library } from './ingestion';
import { copyMediaLibrary } from './media-library';

export default function globalSetup(config: FullConfig) {
  return setUp(
    config,
    { requireBurst: true },
    config.filteredProjects.map(({ name }) => name),
  );
}

export async function setUp(
  config: FullConfig,
  expectations: Expectations,
  hidingProjects: string[] = [],
) {
  const { baseURL, ignoreHTTPSErrors } = config.projects[0]?.use ?? {};
  const temporaryPassword = migrateTemporaryPassword();
  const context = await request.newContext({ baseURL, ignoreHTTPSErrors });
  const response = await context.post('/api/v1/auth/login/mobile', {
    data: { usernameOrEmail: admin.username, password: temporaryPassword },
  });
  if (response.status() !== 200)
    throw new Error(
      'The bootstrap admin cannot sign in with the temporary password anichron-migrate logged, so the database is not fresh. ' +
        'The tests need a new stack, which scripts/verify.sh e2e starts for each run.',
    );
  const { accessToken } = (await response.json()) as { accessToken: string };
  await changePassword(context, accessToken, temporaryPassword, admin.password);
  const libraries: Library[] = [
    { name: mediaUser.username, ...(await createUser(context, mediaUser)) },
  ];
  for (const project of hidingProjects) {
    const user = hideUser(project);
    copyMediaLibrary(project);
    libraries.push({ name: user.username, ...(await createUser(context, user)) });
  }
  const adminToken = await signIn(context, admin.username, admin.password);
  await waitForIngestion(context, adminToken, libraries, expectations);
  await context.dispose();
}

function migrateTemporaryPassword() {
  const repository = (path: string) => fileURLToPath(new URL(`../../../${path}`, import.meta.url));
  return execFileSync(
    repository('scripts/migrate-passphrase.sh'),
    [repository('src/docker-compose.e2e.yml')],
    { encoding: 'utf8' },
  ).trim();
}
