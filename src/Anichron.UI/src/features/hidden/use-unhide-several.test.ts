import { describe, expect, it } from 'vitest';
import { ProblemError, unreachableProblem } from '../../api/problem';
import { failureMessage } from './use-unhide-several';

describe('failureMessage', () => {
  it('uses the service-unavailable message when nothing was sent and the server is unavailable', () => {
    expect(failureMessage(0, new ProblemError(unreachableProblem()), 'hidden.unhideFailed')).toBe(
      'errors.serviceUnavailable',
    );
  });

  it('uses the plain failed message when some items were already sent', () => {
    expect(failureMessage(1, new ProblemError(unreachableProblem()), 'hidden.unhideFailed')).toBe(
      'hidden.unhideFailed',
    );
  });
});
