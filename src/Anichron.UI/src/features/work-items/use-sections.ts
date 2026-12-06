import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import type { WorkItemGroup } from '../../api/work-items';
import { liveGroupOf } from './cache';
import { useShown } from './use-shown';

export type Section = WorkItemGroup | 'Workers';

export function useSections() {
  const queryClient = useQueryClient();
  const { shown, show } = useShown();
  const [expanded, setExpanded] = useState<ReadonlySet<Section>>(new Set());

  function change(section: Section, open: boolean) {
    setExpanded((last) => {
      const next = new Set(last);
      if (open) next.add(section);
      else next.delete(section);
      return next;
    });
  }

  return {
    shown,
    expanded: (section: Section) => expanded.has(section),
    expand: (section: Section) => {
      change(section, true);
    },
    collapse: (section: Section) => {
      change(section, false);
    },
    show: (id: string) => {
      const group = liveGroupOf(queryClient, id);
      if (group) change(group, true);
      show(id);
    },
  };
}

export type Sections = ReturnType<typeof useSections>;
