import { useTranslation } from 'react-i18next';
import type { AdminUserDetail } from '../../../api/users';
import { Alert } from '../../../shared/ui/Alert';
import { Card } from '../../../shared/ui/Card';
import { ConfirmDialog } from '../../../shared/ui/ConfirmDialog';
import { RowButton } from '../../../shared/ui/Row';
import { Switch } from '../../../shared/ui/Switch';
import { TemporaryPasswordDialog } from '../../../shared/ui/TemporaryPasswordDialog';
import { useUserChanges } from './use-user-changes';

export function UserChanges({ user }: { user: AdminUserDetail }) {
  const { t } = useTranslation();
  const changes = useUserChanges(user);
  return (
    <>
      <Card padded={false}>
        <Switch
          isSelected={user.isAdmin}
          isDisabled={changes.busy}
          onChange={(value) => {
            changes.flip('isAdmin', value);
          }}
        >
          {t('users.admin')}
        </Switch>
        <Switch
          isSelected={user.isDisabled}
          isDisabled={changes.busy}
          onChange={(value) => {
            changes.flip('isDisabled', value);
          }}
        >
          {t('users.disabled')}
        </Switch>
      </Card>
      <Alert message={changes.failure} />
      <Card padded={false}>
        <RowButton isDisabled={changes.busy} onPress={changes.askReset}>
          {t('users.resetPassword')}
        </RowButton>
        <RowButton isDisabled={changes.busy} onPress={changes.askDelete}>
          {t('users.delete')}
        </RowButton>
      </Card>
      <ConfirmDialog confirmation={changes.confirmation} />
      {changes.temporary && (
        <TemporaryPasswordDialog
          title={t('users.passwordReset')}
          note={t('users.resetNote', { name: user.username })}
          password={changes.temporary.password}
          onDone={changes.temporary.done}
        >
          <p className="font-semibold">{user.username}</p>
        </TemporaryPasswordDialog>
      )}
    </>
  );
}
