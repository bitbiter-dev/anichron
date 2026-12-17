import type { ParseKeys } from 'i18next';
import { problemOf, type ErrorCode } from '../api/problem';

function failureMessage(error: unknown, failed: ParseKeys): ParseKeys {
  return problemOf(error).code === ('service_unavailable' satisfies ErrorCode)
    ? 'failure.unreachable'
    : failed;
}

export function loadFailure(error: unknown, failed: ParseKeys): ParseKeys | undefined {
  return error != null ? failureMessage(error, failed) : undefined;
}

export function loadedFailure(
  query: { data: unknown; error: unknown },
  failed: ParseKeys,
): ParseKeys | undefined {
  return query.data === undefined ? loadFailure(query.error, failed) : undefined;
}
