import { Controller } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import type { CreatedUser } from '../../../api/admin/users';
import { ActionBar } from '../../../shared/ui/ActionBar';
import { Button } from '../../../shared/ui/Button';
import { Backdrop } from '../../../shared/ui/Backdrop';
import { Band } from '../../../shared/ui/Band';
import { FormField } from '../../../shared/ui/FormField';
import { FormStatus } from '../../../shared/ui/FormStatus';
import { TemporaryPasswordDialog } from '../../../shared/ui/TemporaryPasswordDialog';
import { TwoSidedSwitch } from '../../../shared/ui/TwoSidedSwitch';
import { useNewUser, type NewUserScreen } from './use-new-user';
import { Marks } from './UserBadge';
import { badgesOf } from './users';

export function NewUserPage() {
  const screen = useNewUser();
  return (
    <main className="flex flex-col gap-8 p-4 pt-8">
      <Backdrop />
      <NewUserForm form={screen.form} />
      {screen.created && <Created user={screen.created} done={screen.done} />}
    </main>
  );
}

function NewUserForm({ form }: { form: NewUserScreen['form'] }) {
  const { t } = useTranslation();
  const { control, onSubmit, formError, fieldError, retryIn, blocked } = form;
  return (
    <form className="flex flex-col gap-8" onSubmit={(event) => void onSubmit(event)} noValidate>
      <h1 className="text-title font-bold">{t('users.new.title')}</h1>
      <FormStatus error={formError} retryIn={retryIn} />
      <Band layout="form">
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
      </Band>
      <Band striped>
        <Controller
          control={control}
          name="isAdmin"
          render={({ field }) => (
            <TwoSidedSwitch
              off={t('users.user')}
              on={t('users.admin')}
              tone="role"
              isSelected={field.value}
              onChange={field.onChange}
            />
          )}
        />
      </Band>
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
      isOpen
      title={t('users.created')}
      note={t('users.createdNote')}
      password={user.temporaryPassword}
      onDone={() => {
        done(user.id);
      }}
    >
      <p className="flex items-center gap-2">
        <span className="font-semibold">{user.username}</span>
        <Marks badges={badgesOf({ ...user, isDisabled: false })} />
      </p>
    </TemporaryPasswordDialog>
  );
}
