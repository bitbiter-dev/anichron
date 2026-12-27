import { useMutation } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { Change } from '../../api/assets';
import type { Memory } from '../../api/memories';
import { hideWithUndo, notSaved } from '../../shared/hide-flow';
import type { Flourish, Reaction } from '../../shared/reactions';
import { createToasts } from '../../shared/toasts';
import { interactionMutation } from './day';
import { beforeFrameHides, type ShownMemory } from './shown-memory';
import type { Place } from './story';

interface StoryControls {
  shown: ShownMemory;
  pauseUntilMoved: () => void;
  hiding: (on: boolean) => Place;
  hide: (place?: Place) => Place;
  undo: (place: Place) => void;
  closeFrames: (after: () => void) => void;
}

export function useInteractions(date: string, story: StoryControls) {
  const { api, queryClient } = useRouter().options.context;
  const [toasts] = useState(createToasts);
  const { mutateAsync } = useMutation(interactionMutation(api, queryClient, date));

  function failed(error: unknown) {
    toasts.show({ message: notSaved(error) });
  }

  function send(memory: Memory, change: Change) {
    mutateAsync({ id: memory.id, change }).catch(failed);
  }

  function hideWith(memory: Memory, drop: () => void, restore: () => void) {
    hideWithUndo(
      {
        toasts,
        send: (hidden) => mutateAsync({ id: memory.id, change: { hidden } }),
        drop,
        restore,
      },
      true,
      'story.hidden',
    );
  }

  function hideMemory(memory: Memory, at?: Place) {
    let place = at;
    hideWith(
      memory,
      () => {
        place = story.hide(place);
      },
      () => {
        story.undo(place as Place);
      },
    );
  }

  function hideFrame(frame: Memory) {
    hideWith(
      frame,
      () => undefined,
      () => undefined,
    );
  }

  function hide(memory: Memory, shown: ShownMemory, place?: Place) {
    if (shown.count === 0) {
      story.closeFrames(() => {
        hideMemory(memory, place);
      });
      return;
    }
    void beforeFrameHides(api, queryClient, shown).then(() => {
      hideFrame(memory);
    }, failed);
  }

  return {
    toasts,
    toggle: (flag: Reaction) => (on: boolean) => {
      send(story.shown.cover, { [flag]: on });
      if (on) story.pauseUntilMoved();
    },
    toggleFrame: (frame: Memory) => (flag: Reaction) => (on: boolean) => {
      send(frame, { [flag]: on });
    },
    hide: (flourish: Flourish) => {
      flourish(() => {
        const { shown } = story;
        const place = story.hiding(true);
        return () => {
          story.hiding(false);
          hide(shown.cover, shown, place);
        };
      });
    },
    hideFrame: (frame: Memory) => (flourish: Flourish) => {
      flourish(() => {
        const { shown } = story;
        return () => {
          hide(frame, shown);
        };
      });
    },
  };
}
