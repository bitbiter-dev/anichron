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

interface Loading {
  data: unknown;
  error: unknown;
}

export function failedToLoad(query: Loading) {
  return query.data === undefined && query.error != null;
}

export function loadedFailure(query: Loading, failed: ParseKeys): ParseKeys | undefined {
  return failedToLoad(query) ? failureMessage(query.error, failed) : undefined;
}
