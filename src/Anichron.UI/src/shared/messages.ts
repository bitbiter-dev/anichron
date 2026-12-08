import type { ParseKeys } from 'i18next';
import { problemOf, type ErrorCode, type ValidationCode } from '../api/problem';

export type Messages = ReadonlyMap<ErrorCode | ValidationCode, ParseKeys>;

function shared(): Messages {
  return new Map<ErrorCode | ValidationCode, ParseKeys>([
    ['required', 'errors.required'],
    ['rate_limited', 'errors.rateLimited'],
    ['service_unavailable', 'errors.serviceUnavailable'],
  ]);
}

export function messageKey(
  code: string | undefined,
  own: Messages,
  fallback: ParseKeys = 'errors.generic',
): ParseKeys {
  const known = code as ErrorCode | ValidationCode;
  return own.get(known) ?? shared().get(known) ?? fallback;
}

export function actionFailure(
  error: unknown,
  fallback: ParseKeys,
  own: Messages = new Map(),
): ParseKeys {
  return messageKey(problemOf(error).code, own, fallback);
}
