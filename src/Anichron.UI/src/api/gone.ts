import type { Authorized, Call } from './session';

type Request<T> = (init: { headers: { Authorization: string } }) => Promise<Call<T>>;

export interface Answered<T> {
  value: T;
  status: number;
}

export async function unlessGone<T>(authorized: Authorized, call: Request<T>) {
  const answered = await unless([403, 404], authorized, call);
  return answered && answered.value;
}

export async function unlessMissing<T>(authorized: Authorized, call: Request<T>) {
  const answered = await answeredUnlessMissing(authorized, call);
  return answered && answered.value;
}

export function answeredUnlessMissing<T>(authorized: Authorized, call: Request<T>) {
  return unless([404], authorized, call);
}

async function unless<T>(
  gone: number[],
  authorized: Authorized,
  call: Request<T>,
): Promise<Answered<T> | null> {
  let status = 0;
  try {
    const value = await authorized(async (init) => {
      const answer = await call(init);
      status = answer.response.status;
      return answer;
    });
    return { value, status };
  } catch (error) {
    if (gone.includes(status)) return null;
    throw error;
  }
}
// ci proof for #823, reverted before landing
