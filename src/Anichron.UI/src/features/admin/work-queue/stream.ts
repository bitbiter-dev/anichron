import type { QueryClient } from '@tanstack/react-query';
import type { WorkItems } from '../../../api/admin/work-items';
import { createChanges, isVisible, onVisibilityChange } from '../../../shared/listen';
import { merge } from './cache';

interface StreamState {
  reconnecting: boolean;
  gone: boolean;
}

export function createStream(workItems: Pick<WorkItems, 'follow'>, queryClient: QueryClient) {
  const changes = createChanges();
  let lastEventId: string | undefined;
  let state: StreamState = { reconnecting: false, gone: false };

  function update(change: Partial<StreamState>) {
    state = { ...state, ...change };
    changes.notify();
  }

  return {
    state: () => state,
    subscribe: (cursor: string | undefined, listener: () => void) => {
      const stopListening = changes.subscribe(listener);
      if (cursor === undefined) return stopListening;
      const listedFrom = cursor;
      let controller = new AbortController();

      function stop() {
        controller.abort();
        update({ reconnecting: false });
      }

      function follow() {
        stop();
        if (!isVisible()) return;
        controller = new AbortController();
        void workItems.follow(lastEventId ?? listedFrom, controller.signal, {
          event(id, item) {
            lastEventId = id;
            merge(queryClient, item);
          },
          reconnecting: (reconnecting) => {
            update({ reconnecting });
          },
          gone: () => {
            update({ gone: true });
          },
        });
      }

      follow();
      const stopWatching = onVisibilityChange(follow);
      return () => {
        stopWatching();
        stopListening();
        stop();
      };
    },
  };
}
