import { createToasts } from '../shared/toasts';

const olderToastShownMilliseconds = 1000;

export function createToastReplay() {
  const toasts = createToasts();
  return {
    toasts,
    replay: () => {
      toasts.clear();
      const older = toasts.show({ message: 'password.changed' });
      toasts.show({
        message: 'story.hidden',
        action: { label: 'story.undo', onAction: () => undefined },
      });
      setTimeout(() => toasts.close(older), olderToastShownMilliseconds);
    },
  };
}
