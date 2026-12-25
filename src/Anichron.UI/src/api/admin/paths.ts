import type { paths } from '../generated/v1';

type AdminPath = Extract<
  keyof paths,
  `/api/v1/admin/${string}` | '/api/v1/users' | `/api/v1/users/{userId}${string}`
>;

export type AdminPaths = Pick<paths, AdminPath>;
