import { useTranslation } from 'react-i18next';
import { AccountName } from '../../shared/ui/AccountName';
import { Button } from '../../shared/ui/Button';
import { Card } from '../../shared/ui/Card';
import { CentredPage } from '../../shared/ui/CentredPage';
import { FormField } from '../../shared/ui/FormField';
import { FormStatus } from '../../shared/ui/FormStatus';
import { SignOutButton } from '../../shared/ui/SignOut';
import { useSignedInUser } from '../../shared/use-user';
import { usePasswordForm, type PasswordForm } from './use-password-form';

export function ChangePasswordPage() {
  return (
    <main className="p-4">
      <Card as="section" className="max-w-sm gap-4">
        <PasswordFormFields form={usePasswordForm('home')} />
      </Card>
    </main>
  );
}

export function ForcedPasswordPage() {
  const { t } = useTranslation();
  return (
    <CentredPage title={t('password.forcedTitle')} body={t('password.forcedBody')}>
      <PasswordFormFields form={usePasswordForm('requested')} />
      <SignOutButton />
    </CentredPage>
  );
}

function PasswordFormFields({ form }: { form: PasswordForm }) {
  const { t } = useTranslation();
  const { control, onSubmit, formError, fieldError, fieldCount, retryIn, blocked } = form;
  const { username } = useSignedInUser();
  return (
    <form className="flex flex-col gap-4" onSubmit={(event) => void onSubmit(event)} noValidate>
      <FormStatus error={formError} retryIn={retryIn} />
      <AccountName username={username} />
      <FormField
        control={control}
        name="currentPassword"
        label={t('password.current')}
        type="password"
        autoComplete="current-password"
        error={fieldError('currentPassword')}
        errorCount={fieldCount('currentPassword')}
      />
      <FormField
        control={control}
        name="newPassword"
        label={t('password.new')}
        type="password"
        autoComplete="new-password"
        error={fieldError('newPassword')}
      />
      <FormField
        control={control}
        name="confirmPassword"
        label={t('password.confirm')}
        type="password"
        autoComplete="new-password"
        error={fieldError('confirmPassword')}
      />
      <Button type="submit" isDisabled={blocked} className="mt-2">
        {t('password.submit')}
      </Button>
    </form>
  );
}
