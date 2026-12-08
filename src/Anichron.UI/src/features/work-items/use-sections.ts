import { useState } from 'react';
import { groupOf, type WorkItem, type WorkItemGroup } from '../../api/work-items';
import { useShown } from './use-shown';

export type Section = WorkItemGroup | 'Workers' | 'Schedules';

export function useSections() {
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
    stackOf: (section: Section) => ({
      expanded: expanded.has(section),
      onExpand: () => {
        change(section, true);
      },
      onCollapse: () => {
        change(section, false);
      },
    }),
    show: (item: WorkItem) => {
      change(groupOf(item), true);
      show(item.id);
    },
  };
}

export type Sections = ReturnType<typeof useSections>;
