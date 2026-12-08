import { Controller } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { Button } from '../../shared/ui/Button';
import { Card } from '../../shared/ui/Card';
import { Failed } from '../../shared/ui/Failed';
import { FormField } from '../../shared/ui/FormField';
import { FormStatus } from '../../shared/ui/FormStatus';
import { Select } from '../../shared/ui/Select';
import { useAddConfig, type AddConfigScreen } from './use-add-config';

interface AddConfigProps {
  owner: string | undefined;
  added: () => void;
}

export function AddConfig({ owner, added }: AddConfigProps) {
  const { t } = useTranslation();
  const screen = useAddConfig(owner, added);
  const { control, onSubmit, formError, fieldError, retryIn, blocked } = screen.form;
  return (
    <form
      aria-label={t('storage.add.title')}
      className="flex flex-col gap-4"
      onSubmit={(event) => void onSubmit(event)}
      noValidate
    >
      <h2 className="font-semibold">{t('storage.add.title')}</h2>
      <FormStatus error={formError} retryIn={retryIn} />
      <Card className="gap-4">
        <Owner screen={screen} />
        <FormField
          control={control}
          name="rootPath"
          label={t('storage.add.path')}
          description={t('storage.add.pathNote')}
          autoComplete="off"
          error={fieldError('rootPath')}
        />
      </Card>
      <Button type="submit" isDisabled={blocked} className="self-end">
        {t('storage.add.submit')}
      </Button>
    </form>
  );
}

function Owner({ screen }: { screen: AddConfigScreen }) {
  const { t } = useTranslation();
  const error = screen.form.fieldError('userId');
  if (screen.ownersFailure)
    return <Failed message={screen.ownersFailure} onRetry={screen.retryOwners} />;
  return (
    <Controller
      control={screen.form.control}
      name="userId"
      render={({ field }) => (
        <Select
          label={t('storage.add.owner')}
          placeholder={t('storage.add.chooseOwner')}
          items={screen.owners}
          value={field.value || null}
          onChange={field.onChange}
          isDisabled={screen.locked}
          description={error && t(error)}
        />
      )}
    />
  );
}
