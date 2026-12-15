import { queryOptions, type QueryClient } from '@tanstack/react-query';
import type { ParseKeys } from 'i18next';
import type { ApiClient } from '../../../api/client';
import { usersKey, type AdminUser, type AdminUserDetail, type UserChange } from '../../../api/users';
import { loadFailure } from '../../../shared/failure';
import { shownMarks } from '../../../shared/marks';
import { actionFailure, type Messages } from '../../../shared/messages';
import type { Asking } from '../../../shared/use-confirmation';

function userKey(id: string) {
  return [...usersKey(), id] as const;
}

export function userQuery(api: ApiClient, id: string) {
  return queryOptions({
    queryKey: userKey(id),
    queryFn: ({ signal }) => api.users.get(id, signal),
  });
}

export function failureOf(
  { error }: { error: Error | null },
  failed: ParseKeys = 'users.failed',
): ParseKeys | undefined {
  return loadFailure(error, failed);
}

export function badgesOf(user: Pick<AdminUser, 'isAdmin' | 'isDisabled'>, own = false) {
  const marks = [
    [own, 'users.you'],
    [user.isAdmin, 'users.admin'],
    [user.isDisabled, 'users.disabled'],
  ] as const;
  return shownMarks(marks);
}

export function rowOf(user: AdminUser, viewerId: string) {
  return {
    id: user.id,
    username: user.username,
    email: user.email,
    badges: badgesOf(user, user.id === viewerId),
    storageConfigCount: user.storageConfigCount,
  };
}

export type UserRow = ReturnType<typeof rowOf>;

export type Field = keyof UserChange;
export type Asked = Field | 'delete' | 'reset';

function valuesThatAsk() {
  return { isAdmin: false, isDisabled: true } as const satisfies Record<Field, boolean>;
}

function askedValue(field: Field) {
  return valuesThatAsk()[field];
}

export function asks(field: Field, value: boolean) {
  return value === askedValue(field);
}

export function confirmedChange(field: Field): UserChange {
  return { [field]: askedValue(field) };
}

export function askingOf(asked: Asked, user: AdminUserDetail, alert: boolean): Asking {
  return {
    prefix: `users.confirm.${asked}`,
    alert,
    values: { name: user.username, count: user.assetCount },
  };
}

function changeMessages(): Messages {
  return new Map([['user_work_running', 'users.errors.workRunning']]);
}

export function changeFailure(error: Error | null): ParseKeys | undefined {
  return error ? actionFailure(error, 'errors.generic', changeMessages()) : undefined;
}

export function reread(queryClient: QueryClient) {
  return queryClient.invalidateQueries({ queryKey: usersKey() });
}

export function changed(queryClient: QueryClient, detail: AdminUserDetail, saved: AdminUser) {
  queryClient.setQueryData(userKey(detail.id), { ...detail, ...saved });
  queryClient.setQueryData<AdminUser[]>(usersKey(), (list) =>
    list?.map((user) => (user.id === saved.id ? saved : user)),
  );
}

export function dropFromList(queryClient: QueryClient, id: string) {
  queryClient.setQueryData<AdminUser[]>(usersKey(), (list) =>
    list?.filter((user) => user.id !== id),
  );
}

export function forgetIfGone<T>(queryClient: QueryClient, id: string, then?: (result: T) => void) {
  return (result: T | null) => {
    if (result === null) queryClient.setQueryData(userKey(id), null);
    else then?.(result);
  };
}
