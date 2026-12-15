import { useTranslation } from 'react-i18next';
import { useSignOut } from '../use-sign-out';
import { Button } from './Button';

export function SignOutButton() {
  const { t } = useTranslation();
  return (
    <Button variant="danger" onPress={useSignOut()} className="self-start px-0">
      {t('signOut')}
    </Button>
  );
}
