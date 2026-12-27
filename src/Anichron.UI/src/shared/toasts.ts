import type { ParseKeys } from 'i18next';
import {
  UNSTABLE_ToastQueue as ToastQueue,
  type QueuedToast as AriaQueuedToast,
} from 'react-aria-components';
import { createChanges } from './listen';
import { motionTiming } from './ui/motion-timing';

export interface ToastAction {
  label: ParseKeys;
  onAction: () => void;
}

export interface ToastMessage {
  message: ParseKeys;
  values?: Record<string, number>;
  action?: ToastAction;
}

export type QueuedToast = AriaQueuedToast<ToastMessage>;

export type Toasts = ReturnType<typeof createToasts>;

const toastMilliseconds = 5000;

class LeavingQueue extends ToastQueue<ToastMessage> {
  readonly leaving = new WeakSet<QueuedToast>();
  readonly changes = createChanges();

  override close(key: string) {
    const toast = this.visibleToasts.find((shown) => shown.key === key);
    if (!toast || this.leaving.has(toast)) return false;
    if (motionTiming().milliseconds('duration-shrink') === 0) super.close(key);
    else {
      this.leaving.add(toast);
      this.changes.notify();
    }
    return true;
  }

  remove(key: string) {
    super.close(key);
  }
}

export function createToasts() {
  const queue = new LeavingQueue();

  function show(toast: ToastMessage) {
    const replaced = toast.action
      ? queue.visibleToasts.filter(({ content }) => content.action)
      : [];
    const key = queue.add(toast, { timeout: toastMilliseconds });
    for (const older of replaced) queue.close(older.key);
    return key;
  }

  return {
    queue,
    show,
    close: (key: string) => queue.close(key),
    clear: () => {
      queue.clear();
    },
    remove: (key: string) => {
      queue.remove(key);
    },
    leaving: {
      watch: queue.changes.subscribe,
      has: (toast: QueuedToast) => queue.leaving.has(toast),
    },
  };
}
