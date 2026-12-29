import { useTranslation } from 'react-i18next';
import { InfoButton } from './InfoButton';

interface ListTitleProps {
  title: string;
  about: string;
  total: number | undefined;
}

export function ListTitle({ title, about, total }: ListTitleProps) {
  const { t } = useTranslation();
  return (
    <div className="flex min-h-11 items-center gap-3 max-zoomed:flex-wrap">
      <h1 className="text-title font-bold max-zoomed:wrap-anywhere max-zoomed:hyphens-auto">
        {title}
      </h1>
      <InfoButton label={t('library.about')}>{about}</InfoButton>
      {total !== undefined && (
        <span className="ml-auto text-fg-muted tabular-nums">{t('library.total', { total })}</span>
      )}
    </div>
  );
}
