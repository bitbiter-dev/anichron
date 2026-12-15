import { useRouter } from '@tanstack/react-router';

export function useSignOut() {
  const { api } = useRouter().options.context;
  return () => void api.session.logout();
}
