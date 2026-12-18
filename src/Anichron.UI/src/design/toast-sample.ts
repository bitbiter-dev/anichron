import { createToasts, type ToastMessage } from '../shared/toasts';

export function toastsShowing(messages: readonly ToastMessage[]) {
  const toasts = createToasts();
  for (const message of messages) toasts.queue.add(message);
  return toasts;
}
