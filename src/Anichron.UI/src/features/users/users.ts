import { queryOptions } from '@tanstack/react-query';
import type { ParseKeys } from 'i18next';
import type { ApiClient } from '../../api/client';
import type { AdminUser } from '../../api/users';
import { failureMessage } from '../../shared/failure';

export function usersQuery(api: ApiClient) {
  return queryOptions({
    queryKey: ['users'] as const,
    queryFn: ({ signal }) => api.users.list(signal),
  });
}

export function userQuery(api: ApiClient, id: string) {
  return queryOptions({
    queryKey: ['users', id] as const,
    queryFn: ({ signal }) => api.users.get(id, signal),
  });
}

export function failureOf(
  { error }: { error: Error | null },
  failed: ParseKeys = 'users.failed',
): ParseKeys | undefined {
  return error ? failureMessage(error, failed) : undefined;
}

export function rowOf(user: AdminUser, viewerId: string) {
  const marks = [
    [user.id === viewerId, 'users.you'],
    [user.isAdmin, 'users.admin'],
    [user.isDisabled, 'users.disabled'],
  ] as const;
  return {
    id: user.id,
    username: user.username,
    email: user.email,
    badges: marks.filter(([shown]) => shown).map(([, label]) => label),
    storageConfigCount: user.storageConfigCount,
  };
}

export type UserRow = ReturnType<typeof rowOf>;
