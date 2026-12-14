import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { type WorkItem, type WorkItemGroup, workItemGroups } from '../../api/work-items';
import { pageStateOf, usePaging } from '../../shared/use-paging';
import { countsQuery, listQuery, liveQuery, rowsOf } from './cache';
import type { ShownItem } from './use-shown';
import { failureOf } from './view';

function focus(element: HTMLElement | null) {
  element?.focus();
}

export function useList(group: WorkItemGroup, shown: ShownItem | null) {
  const { api } = useRouter().options.context;
  const { query, paging } = usePaging(listQuery(api, group));
  const counts = useQuery(countsQuery(api)).data;
  const items = rowsOf(group, query.data?.pages ?? [], useQuery(liveQuery()).data ?? {}, shown?.id);
  return {
    items,
    size: counts?.[workItemGroups()[group].count] ?? items.length,
    rowOf: (item: WorkItem) => {
      const isShown = item.id === shown?.id;
      return {
        key: shown && isShown ? `${item.id}:${String(shown.press)}` : item.id,
        shown: isShown,
        focus: isShown ? focus : undefined,
      };
    },
    ...pageStateOf(query, items.length),
    failure: query.data ? undefined : failureOf(query),
    attach: paging.attach,
  };
}

export type WorkItemListScreen = ReturnType<typeof useList>;
