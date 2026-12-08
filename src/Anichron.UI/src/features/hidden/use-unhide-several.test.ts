import { describe, expect, it } from 'vitest';
import { ProblemError, unreachableProblem } from '../../api/problem';
import { unhideFailureMessage } from './use-unhide-several';

describe('unhideFailureMessage', () => {
  it('uses the service-unavailable message when nothing was sent and the server is unavailable', () => {
    expect(unhideFailureMessage(0, new ProblemError(unreachableProblem()))).toBe(
      'errors.serviceUnavailable',
    );
  });

  it('uses the plain failed message when some items were already sent', () => {
    expect(unhideFailureMessage(1, new ProblemError(unreachableProblem()))).toBe(
      'hidden.unhideFailed',
    );
  });
});
