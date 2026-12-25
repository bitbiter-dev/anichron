import { useRouter } from '@tanstack/react-router';

export function useAdminContext() {
  const { api, queryClient, back } = useRouter().options.context;
  return { api: api.admin, queryClient, back };
}
