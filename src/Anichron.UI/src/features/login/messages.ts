import type { Messages } from '../../shared/messages';

export function loginMessages(): Messages {
  return new Map([
    ['invalid_credentials', 'login.errors.invalidCredentials'],
    ['account_disabled', 'login.errors.accountDisabled'],
    ['sign_in_cooldown', 'login.errors.signInCooldown'],
  ]);
}

export function loginCounted(): Messages {
  return new Map([['invalid_credentials', 'login.errors.triesLeft']]);
}
