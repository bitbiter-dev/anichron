import { useState } from 'react';
import { groupOf, type WorkItem, type WorkItemGroup } from '../../../api/admin/work-items';
import { useShown } from './use-shown';

export type Section = WorkItemGroup | 'Workers' | 'Schedules';

export function useSections(linked: WorkItem | null = null) {
  const { shown, show } = useShown(linked?.id);
  const [expanded, setExpanded] = useState<ReadonlySet<Section>>(
    () => new Set(linked && [groupOf(linked)]),
  );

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
    foldOf: (section: Section) => ({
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
