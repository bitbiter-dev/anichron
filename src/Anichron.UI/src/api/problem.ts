import { z } from 'zod/mini';
import type { components } from './generated/v1';

export type ErrorCode = components['schemas']['ErrorCode'];

export type ValidationCode = 'required' | 'mismatch';

export interface Problem {
  code: string | undefined;
  fields: Readonly<Partial<Record<string, string>>>;
  retryAfterSeconds: number;
  triesLeft: number | undefined;
}

function problemBody() {
  return z.catch(
    z.object({
      code: z.catch(z.optional(z.string()), undefined),
      triesLeft: z.catch(z.optional(z.number()), undefined),
      errors: z.catch(
        z.record(
          z.string(),
          z.pipe(
            z.tuple([z.string()], z.string()),
            z.transform(([first]) => first),
          ),
        ),
        {},
      ),
    }),
    { code: undefined, triesLeft: undefined, errors: {} },
  );
}

export function unknownProblem(): Problem {
  return { code: undefined, fields: {}, retryAfterSeconds: 0, triesLeft: undefined };
}

export function unreachableProblem(): Problem {
  return {
    code: 'service_unavailable' satisfies ErrorCode,
    fields: {},
    retryAfterSeconds: 0,
    triesLeft: undefined,
  };
}

export class ProblemError extends Error {
  readonly problem: Problem;

  constructor(problem: Problem) {
    super(problem.code);
    this.problem = problem;
  }
}

export function problemOf(error: unknown) {
  return error instanceof ProblemError ? error.problem : unknownProblem();
}

export function toProblem(error: unknown, response: Response): Problem {
  const body = problemBody().parse(error);
  return {
    code: body.code,
    fields: body.errors,
    retryAfterSeconds: Number(response.headers.get('Retry-After')) || 0,
    triesLeft: body.triesLeft,
  };
}

export function triesLeftOf(problem: Problem | undefined) {
  return problem?.code === ('invalid_credentials' satisfies ErrorCode)
    ? problem.triesLeft
    : undefined;
}

export function fieldCodes<F extends string>(problem: Problem, fields: readonly F[]) {
  return fields
    .filter((field) => field in problem.fields)
    .map((field) => [field, problem.fields[field]] as const);
}
