import { createOpenApiHttp } from 'openapi-msw';
import type { paths } from '../../api/generated/v1';
import type { AdminUser } from '../../api/users';
import { adminSession } from './auth';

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
  onRequest: (bearer: string | null) => void = () => undefined,
) {
  return http.get('/api/v1/users', async ({ request, response }) => {
    onRequest(request.headers.get('Authorization'));
    const users = await answer();
    return users instanceof Response ? response.untyped(users) : response(200).json(users);
  });
}
