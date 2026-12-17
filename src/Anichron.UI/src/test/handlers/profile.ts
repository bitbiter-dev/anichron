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

export function languageFails(status = 500, code = 'internal') {
  return http.put('/api/v1/users/me/language', ({ response }) =>
    response.untyped(problemResponse(status, code)),
  );
}

export function profileAnswers(
  user: Partial<Schemas['UserProfileResponse']>,
  answered: Promise<unknown> = Promise.resolve(),
) {
  return http.get('/api/v1/users/me', async ({ response }) => {
    await answered;
    return response(200).json({ ...miraSession.user, ...user });
  });
}

export function sessionWith(
  user: Partial<Schemas['UserProfileResponse']>,
): Schemas['SessionResponse'] {
  return { ...miraSession, user: { ...miraSession.user, ...user } };
}

export function sessionIn(language: string | null) {
  return sessionWith({ language });
}

export function openingSaves(
  onSave: (enabled: boolean) => void = () => undefined,
  saved: Promise<unknown> = Promise.resolve(),
) {
  return http.put('/api/v1/users/me/opening', async ({ request, response }) => {
    onSave((await request.json()).enabled);
    await saved;
    return response(204).empty();
  });
}

export function openingFails(status: number, code: string) {
  return http.put('/api/v1/users/me/opening', ({ response }) =>
    response.untyped(problemResponse(status, code)),
  );
}

export function reactionsSaves(
  onSave: (enabled: boolean) => void = () => undefined,
  saved: Promise<unknown> = Promise.resolve(),
) {
  return http.put('/api/v1/users/me/reactions', async ({ request, response }) => {
    onSave((await request.json()).enabled);
    await saved;
    return response(204).empty();
  });
}

export function reactionsFails(status: number, code: string) {
  return http.put('/api/v1/users/me/reactions', ({ response }) =>
    response.untyped(problemResponse(status, code)),
  );
}

export function yearChangeSaves(
  onSave: (enabled: boolean) => void = () => undefined,
  saved: Promise<unknown> = Promise.resolve(),
) {
  return http.put('/api/v1/users/me/year-change', async ({ request, response }) => {
    onSave((await request.json()).enabled);
    await saved;
    return response(204).empty();
  });
}

export function yearChangeFails(status: number, code: string) {
  return http.put('/api/v1/users/me/year-change', ({ response }) =>
    response.untyped(problemResponse(status, code)),
  );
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

export function glassSaves(
  onSave: (glass: Schemas['SetGlassRequest']['glass']) => void = () => undefined,
  saved: Promise<unknown> = Promise.resolve(),
) {
  return http.put('/api/v1/users/me/glass', async ({ request, response }) => {
    onSave((await request.json()).glass);
    await saved;
    return response(204).empty();
  });
}

export function glassFails(status: number, code: string) {
  return http.put('/api/v1/users/me/glass', ({ response }) =>
    response.untyped(problemResponse(status, code)),
  );
}
