import type { Authorized, Call } from './session';

export async function unlessGone<T>(
  authorized: Authorized,
  call: (init: { headers: { Authorization: string } }) => Promise<Call<T>>,
): Promise<T | null> {
  const gone = [403, 404];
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
