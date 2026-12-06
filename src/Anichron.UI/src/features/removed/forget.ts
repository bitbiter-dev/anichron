import type { Chunked } from '../../shared/chunks';
import type { ToastMessage } from '../../shared/toasts';

function sentToast(forgot: number, back: number): ToastMessage | null {
  if (back === 0)
    return forgot === 0 ? null : { message: 'removed.forgot', values: { count: forgot } };
  return forgot === 0
    ? { message: 'removed.notForgotten', values: { count: back } }
    : { message: 'removed.forgotSomeBack', values: { forgot, count: back } };
}

export function toastsOf({ sent, applied, unsent }: Chunked): ToastMessage[] {
  const forgot = sent.filter((id) => applied.has(id)).length;
  const failed: ToastMessage | null =
    unsent.length === 0
      ? null
      : { message: 'removed.forgetFailed', values: { count: unsent.length } };
  return [sentToast(forgot, sent.length - forgot), failed].filter((toast) => toast !== null);
}
