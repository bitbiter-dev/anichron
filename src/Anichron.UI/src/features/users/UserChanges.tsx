import { useTranslation } from 'react-i18next';
import type { AdminUserDetail } from '../../api/users';
import { Alert } from '../../shared/ui/Alert';
import { Card } from '../../shared/ui/Card';
import { Modal } from '../../shared/ui/Modal';
import { RowButton } from '../../shared/ui/Row';
import { Switch } from '../../shared/ui/Switch';
import { useUserChanges, type ChangesScreen } from './use-user-changes';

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
        <RowButton isDisabled={changes.busy} onPress={changes.askDelete}>
          {t('users.delete')}
        </RowButton>
      </Card>
      <Confirmation confirmation={changes.confirmation} />
    </>
  );
}

function Confirmation({ confirmation }: { confirmation: ChangesScreen['confirmation'] }) {
  const { t } = useTranslation();
  if (!confirmation) return null;
  const { values } = confirmation;
  return (
    <Modal
      alert={confirmation.alert}
      title={t(confirmation.title, values)}
      onClose={confirmation.cancel}
      buttons={{
        dismiss: t('users.cancel'),
        action: {
          label: t(confirmation.action, values),
          onPress: confirmation.confirm,
          variant: 'danger',
        },
      }}
    >
      <p>{t(confirmation.body, values)}</p>
    </Modal>
  );
}
