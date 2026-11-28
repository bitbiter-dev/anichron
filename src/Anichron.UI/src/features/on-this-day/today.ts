import { onVisible } from '../../shared/listen';
import { localDate } from './day';

export function createToday(restart: () => Promise<void>) {
  let today = localDate();
  return {
    today: () => today,
    subscribe: (listener: () => void) =>
      onVisible(() => {
        const now = localDate();
        if (now === today) return;
        void restart().then(() => {
          today = now;
          listener();
        });
      }),
  };
}
