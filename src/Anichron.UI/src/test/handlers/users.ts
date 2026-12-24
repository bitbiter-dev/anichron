import { createOpenApiHttp } from 'openapi-msw';
import type { paths } from '../../api/generated/v1';
import type {
  AdminUser,
  AdminUserDetail,
  CreatedUser,
  NewUser,
  PasswordReset,
  UserChange,
} from '../../api/admin/users';
import { adminSession } from './auth';
import { answerOf } from './answer';

type Answer = AdminUser[] | Response;

const http = createOpenApiHttp<paths>();

export function adminUser(overrides: Partial<AdminUser> = {}): AdminUser {
  return {
    id: '0199a1b2-c3d4-7e5f-8a9b-000000000001',
    username: 'mira',
    email: 'mira@example.com',
    isAdmin: false,
    isDisabled: false,
    storageConfigCount: 1,
    ...overrides,
  };
}

export const viewingAdmin = adminUser({
  id: adminSession.user.id,
  username: adminSession.user.username,
  email: adminSession.user.email,
  isAdmin: true,
  storageConfigCount: 0,
});

export function usersAnswer(
  answer: () => Answer | Promise<Answer>,
  onRequest: (authorization: string | null) => void = () => undefined,
) {
  return http.get('/api/v1/users', async ({ request, response }) => {
    onRequest(request.headers.get('Authorization'));
    const users = await answer();
    return answerOf(response, users);
  });
}

export function userDetail(overrides: Partial<AdminUserDetail> = {}): AdminUserDetail {
  return { ...adminUser(), assetCount: 0, ...overrides };
}

export function userAnswer(
  answer: (id: string) => AdminUserDetail | Response | Promise<AdminUserDetail | Response>,
  onRequest: (authorization: string | null) => void = () => undefined,
) {
  return http.get('/api/v1/users/{userId}', async ({ params, request, response }) => {
    onRequest(request.headers.get('Authorization'));
    const user = await answer(params.userId);
    return answerOf(response, user);
  });
}

export function userChangeAnswer(
  answer: (id: string, change: UserChange) => AdminUser | Response | Promise<AdminUser | Response>,
) {
  return http.patch('/api/v1/users/{userId}', async ({ params, request, response }) => {
    const user = await answer(params.userId, await request.json());
    return answerOf(response, user);
  });
}

export function userDeleteAnswer(
  answer: (id: string) => Response | undefined | Promise<Response | undefined>,
) {
  return http.delete('/api/v1/users/{userId}', async ({ params, response }) => {
    const failure = await answer(params.userId);
    return failure ? response.untyped(failure) : response(204).empty();
  });
}

export function userCreateAnswer(
  answer: (user: NewUser) => CreatedUser | Response | Promise<CreatedUser | Response>,
  onRequest: (authorization: string | null) => void = () => undefined,
) {
  return http.post('/api/v1/users', async ({ request, response }) => {
    onRequest(request.headers.get('Authorization'));
    return answerOf(response, await answer(await request.json()), { status: 201 });
  });
}

export function userResetAnswer(
  answer: (id: string) => PasswordReset | Response | Promise<PasswordReset | Response>,
) {
  return http.post('/api/v1/users/{userId}/password-reset', async ({ params, response }) => {
    return answerOf(response, await answer(params.userId));
  });
}
