import { KeyRound, Trash2 } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import type { AdminUserDetail } from '../../../api/admin/users';
import { ActionBar } from '../../../shared/ui/ActionBar';
import { Alert } from '../../../shared/ui/Alert';
import { Band } from '../../../shared/ui/Band';
import { ConfirmDialog } from '../../../shared/ui/ConfirmDialog';
import { PillAction } from '../../../shared/ui/PillAction';
import { TemporaryPasswordDialog } from '../../../shared/ui/TemporaryPasswordDialog';
import { TwoSidedSwitch } from '../../../shared/ui/TwoSidedSwitch';
import { useUserChanges } from './use-user-changes';

export function UserChanges({ user }: { user: AdminUserDetail }) {
  const { t } = useTranslation();
  const changes = useUserChanges(user);
  return (
    <>
      <Band striped>
        <TwoSidedSwitch
          off={t('users.enabled')}
          on={t('users.disabled')}
          tone="access"
          isSelected={user.isDisabled}
          isDisabled={changes.busy}
          onChange={(value) => {
            changes.flip('isDisabled', value);
          }}
        />
        <TwoSidedSwitch
          off={t('users.user')}
          on={t('users.admin')}
          tone="role"
          isSelected={user.isAdmin}
          isDisabled={changes.busy}
          onChange={(value) => {
            changes.flip('isAdmin', value);
          }}
        />
      </Band>
      <Alert message={changes.failure} />
      <ActionBar>
        <div className="grid w-full max-w-md grid-cols-2 gap-2">
          <PillAction icon={KeyRound} isDisabled={changes.busy} onPress={changes.askReset}>
            {t('users.resetPassword')}
          </PillAction>
          <PillAction
            icon={Trash2}
            tone="danger"
            isDisabled={changes.busy}
            onPress={changes.askDelete}
          >
            {t('users.delete')}
          </PillAction>
        </div>
      </ActionBar>
      <ConfirmDialog confirmation={changes.confirmation} />
      {changes.temporary && (
        <TemporaryPasswordDialog
          key={changes.temporary.password}
          isOpen={changes.temporary.isOpen}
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
