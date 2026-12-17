import { useTranslation } from 'react-i18next';
import { buttonStyles } from '../shared/ui/Button';
import { CentredPage } from '../shared/ui/CentredPage';
import { RouteLink } from '../shared/ui/RouteLink';

export function NotFound() {
  const { t } = useTranslation();
  return (
    <CentredPage title={t('notFound.title')} body={t('notFound.body')}>
      <RouteLink to="/" look={(state) => buttonStyles({ ...state, class: 'mt-2' })}>
        {t('notFound.home')}
      </RouteLink>
    </CentredPage>
  );
}
