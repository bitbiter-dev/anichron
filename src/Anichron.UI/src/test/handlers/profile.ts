import { createOpenApiHttp } from 'openapi-msw';
import type { components, paths } from '../../api/generated/v1';
import { miraSession, problemResponse } from './auth';

type Schemas = components['schemas'];

const http = createOpenApiHttp<paths>();

export function languageSaves(onSave: (language: string | null) => void = () => undefined) {
  return http.put('/api/v1/users/me/language', async ({ request, response }) => {
    onSave((await request.json()).language);
    return response(204).empty();
  });
}

export function languageFails() {
  return http.put('/api/v1/users/me/language', ({ response }) =>
    response.untyped(problemResponse(500, 'internal')),
  );
}

export function profileAnswers(user: Partial<Schemas['UserProfileResponse']>) {
  return http.get('/api/v1/users/me', ({ response }) =>
    response(200).json({ ...miraSession.user, ...user }),
  );
}

export function sessionIn(language: string | null): Schemas['SessionResponse'] {
  return { ...miraSession, user: { ...miraSession.user, language } };
}

export function profileFails() {
  return http.get('/api/v1/users/me', ({ response }) =>
    response.untyped(problemResponse(503, 'service_unavailable')),
  );
}

export function profileCounts(onRead: () => void) {
  return http.get('/api/v1/users/me', ({ response }) => {
    onRead();
    return response(200).json(miraSession.user);
  });
}
