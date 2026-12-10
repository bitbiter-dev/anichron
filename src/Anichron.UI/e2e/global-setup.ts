import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { request, type FullConfig } from '@playwright/test';
import { admin, changePassword, createUser, mediaUser, signIn } from './accounts';
import { waitForIngestion } from './ingestion';

export default async function globalSetup(config: FullConfig) {
  const { baseURL, ignoreHTTPSErrors } = config.projects[0]?.use ?? {};
  const temporaryPassword = process.env.E2E_TEMPORARY_PASSWORD ?? migrateTemporaryPassword();
  const context = await request.newContext({ baseURL, ignoreHTTPSErrors });
  const response = await context.post('/api/v1/auth/login/mobile', {
    data: { usernameOrEmail: admin.username, password: temporaryPassword },
  });
  if (response.status() !== 200)
    throw new Error(
      'The bootstrap admin cannot sign in with the temporary password anichron-migrate logged, so the database is not fresh. ' +
        'Restart it: docker compose -f src/docker-compose.e2e.yml down, then up.',
    );
  const { accessToken } = (await response.json()) as { accessToken: string };
  await changePassword(context, accessToken, temporaryPassword, admin.password);
  const { storageConfigId } = await createUser(context, mediaUser);
  const adminToken = await signIn(context, admin.username, admin.password);
  await waitForIngestion(context, adminToken, storageConfigId);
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
