import { useMutation } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import type { Change, Flag } from '../../api/assets';
import type { Memory } from '../../api/memories';
import { hideWithUndo, notSaved } from '../../shared/hide-flow';
import { createToasts } from '../../shared/toasts';
import { otherFrames } from './burst';
import { burstQuery, interactionMutation } from './day';
import type { Place } from './story';

export type Toggle = Exclude<Flag, 'hidden'>;

interface StoryControls {
  memory: Memory;
  hide: (place?: Place) => Place;
  undo: (place: Place) => void;
  closeDetails: () => void;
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

  function hideMemory(memory: Memory) {
    let place: Place | undefined;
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

  function hide(memory: Memory) {
    const cover = story.memory;
    if (otherFrames(cover) < 1) {
      story.closeDetails();
      hideMemory(memory);
      return;
    }
    void queryClient.query({ ...burstQuery(api, cover), staleTime: 'static' }).then(() => {
      hideFrame(memory);
    }, failed);
  }

  return {
    toasts,
    toggle: (flag: Toggle) => (on: boolean) => {
      send(story.memory, { [flag]: on });
    },
    toggleFrame: (frame: Memory) => (flag: Toggle) => (on: boolean) => {
      send(frame, { [flag]: on });
    },
    hide: () => {
      hide(story.memory);
    },
    hideFrame: hide,
  };
}
