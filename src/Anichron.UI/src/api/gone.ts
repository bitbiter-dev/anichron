import type { Authorized, Call } from './session';

type Request<T> = (init: { headers: { Authorization: string } }) => Promise<Call<T>>;

export function unlessGone<T>(authorized: Authorized, call: Request<T>) {
  return unless([403, 404], authorized, call);
}

export function unlessMissing<T>(authorized: Authorized, call: Request<T>) {
  return unless([404], authorized, call);
}

async function unless<T>(
  gone: number[],
  authorized: Authorized,
  call: Request<T>,
): Promise<T | null> {
  let status = 0;
  try {
    return await authorized(async (init) => {
      const answer = await call(init);
      status = answer.response.status;
      return answer;
    });
  } catch (error) {
    if (gone.includes(status)) return null;
    throw error;
  }
}
