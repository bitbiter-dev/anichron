import { QueryClient } from '@tanstack/react-query';
import { expect, it } from 'vitest';
import { usersKey } from '../../../api/admin/users';
import { reread } from './users';

it('rereads the users and nothing else', async () => {
  const client = new QueryClient();
  client.setQueryData([...usersKey(), 'cleo'], 'cleo');
  client.setQueryData(['storage-configs'], 'other');

  await reread(client);

  expect(client.getQueryState([...usersKey(), 'cleo'])?.isInvalidated).toBe(true);
  expect(client.getQueryState(['storage-configs'])?.isInvalidated).toBe(false);
});
