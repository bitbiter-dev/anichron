import { useTranslation } from 'react-i18next';
import { Card } from '../../../shared/ui/Card';
import { RowLink } from '../../../shared/ui/Row';

export function AdminPage() {
  const { t } = useTranslation();
  return (
    <main className="flex flex-col gap-6 p-4">
      <Card padded={false}>
        <RowLink to="/admin/users">{t('users.title')}</RowLink>
        <div className="border-t border-border">
          <RowLink to="/admin/storage">{t('storage.title')}</RowLink>
        </div>
        <div className="border-t border-border">
          <RowLink to="/admin/work-items">{t('workItems.title')}</RowLink>
        </div>
      </Card>
    </main>
  );
}
