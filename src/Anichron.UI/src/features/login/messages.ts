import type { ErrorCode, Problem } from '../../api/problem';
import type { Messages } from '../../shared/messages';

function invalidCredentials(): ErrorCode {
  return 'invalid_credentials';
}

export function loginMessages(): Messages {
  return new Map([
    [invalidCredentials(), 'login.errors.invalidCredentials'],
    ['account_disabled', 'login.errors.accountDisabled'],
    ['sign_in_cooldown', 'login.errors.signInCooldown'],
  ]);
}

export function triesLeftOf(problem: Problem | undefined) {
  return problem?.code === invalidCredentials() ? problem.triesLeft : undefined;
}
