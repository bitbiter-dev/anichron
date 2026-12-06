import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { UserPreferences } from '../../api/preferences';

export function useYearTransitionToggle() {
  const { api } = useRouter().options.context;
  const queryClient = useQueryClient();
  const { data: prefs } = useQuery<UserPreferences>({
    queryKey: ['preferences'],
    queryFn: ({ signal }) => api.preferences.get(signal),
    staleTime: Infinity,
  });
  const mutation = useMutation({
    mutationFn: (value: boolean) => api.preferences.patch({ storyYearTransitionEnabled: value }),
    onMutate: (value) => {
      queryClient.setQueryData<UserPreferences>(['preferences'], (old) => ({
        ...old,
        storyYearTransitionEnabled: value,
      }));
    },
    onError: () => {
      // Stryker disable next-line ObjectLiteral,ArrayDeclaration
      void queryClient.invalidateQueries({ queryKey: ['preferences'] });
    },
  });
  return {
    enabled: prefs?.storyYearTransitionEnabled ?? true,
    loaded: prefs !== undefined,
    toggle: (v: boolean) => {
      mutation.mutate(v);
    },
  };
}
