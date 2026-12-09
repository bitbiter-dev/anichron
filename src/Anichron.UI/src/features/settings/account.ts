import { useSignedInUser } from '../../shared/use-user';

export function useAccount() {
  const { username } = useSignedInUser();
  return { name: username, initial: username.charAt(0).toUpperCase() };
}
