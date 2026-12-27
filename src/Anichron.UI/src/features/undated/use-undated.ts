import { useRouter } from '@tanstack/react-router';
import { usePagedList } from '../../shared/use-paged-list';
import { mediaOf, undatedQuery } from './undated';

export function useUndated() {
  const { api } = useRouter().options.context;
  return usePagedList(undatedQuery(api), mediaOf, 'undated.failed');
}

export type UndatedScreen = ReturnType<typeof useUndated>;
