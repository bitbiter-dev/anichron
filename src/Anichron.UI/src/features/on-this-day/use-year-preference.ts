import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';

function useYearTransitionEnabled(): boolean {
  const { api } = useRouter().options.context;
  const { data } = useQuery({
    queryKey: ['preferences'],
    queryFn: ({ signal }) => api.preferences.get(signal),
    staleTime: Infinity,
  });
  return data?.storyYearTransitionEnabled ?? true;
}

export function useYearTransition(year: number | null) {
  return useYearTransitionEnabled() ? year : null;
}
