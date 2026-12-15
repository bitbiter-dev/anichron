import { Controller } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import type { CreatedUser } from '../../../api/users';
import { ActionBar } from '../../../shared/ui/ActionBar';
import { Button } from '../../../shared/ui/Button';
import { Card } from '../../../shared/ui/Card';
import { FormField } from '../../../shared/ui/FormField';
import { FormStatus } from '../../../shared/ui/FormStatus';
import { Switch } from '../../../shared/ui/Switch';
import { TemporaryPasswordDialog } from '../../../shared/ui/TemporaryPasswordDialog';
import { useNewUser, type NewUserScreen } from './use-new-user';
import { UserBadges } from './UserBadge';
import { badgesOf } from './users';

export function NewUserPage() {
  const screen = useNewUser();
  return (
    <main className="flex flex-col gap-4 p-4">
      <NewUserForm form={screen.form} />
      {screen.created && <Created user={screen.created} done={screen.done} />}
    </main>
  );
}

function NewUserForm({ form }: { form: NewUserScreen['form'] }) {
  const { t } = useTranslation();
  const { control, onSubmit, formError, fieldError, retryIn, blocked } = form;
  return (
    <form className="flex flex-col gap-4" onSubmit={(event) => void onSubmit(event)} noValidate>
      <FormStatus error={formError} retryIn={retryIn} />
      <Card className="gap-4">
        <FormField
          control={control}
          name="username"
          label={t('users.username')}
          description={t('users.new.usernameNote')}
          autoComplete="off"
          error={fieldError('username')}
        />
        <FormField
          control={control}
          name="email"
          label={t('users.email')}
          type="email"
          autoComplete="off"
          error={fieldError('email')}
        />
      </Card>
      <Card padded={false}>
        <Controller
          control={control}
          name="isAdmin"
          render={({ field }) => (
            <Switch isSelected={field.value} onChange={field.onChange}>
              {t('users.admin')}
            </Switch>
          )}
        />
      </Card>
      <ActionBar>
        <Button type="submit" isDisabled={blocked}>
          {t('users.new.submit')}
        </Button>
      </ActionBar>
    </form>
  );
}

function Created({ user, done }: { user: CreatedUser; done: NewUserScreen['done'] }) {
  const { t } = useTranslation();
  return (
    <TemporaryPasswordDialog
      title={t('users.created')}
      note={t('users.createdNote')}
      password={user.temporaryPassword}
      onDone={() => {
        done(user.id);
      }}
    >
      <p className="flex items-center gap-2">
        <span className="font-semibold">{user.username}</span>
        <UserBadges badges={badgesOf({ ...user, isDisabled: false })} />
      </p>
    </TemporaryPasswordDialog>
  );
}
