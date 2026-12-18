import type { LinkProps } from '@tanstack/react-router';
import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { linkStyles } from './Row';
import { RouteLink } from './RouteLink';

interface Back {
  to: LinkProps['to'];
  label: ParseKeys;
}

export function NotFoundNotice({
  body = 'notFound.body',
  back,
}: {
  body?: ParseKeys;
  back?: Back;
}) {
  const { t } = useTranslation();
  return (
    <section className="flex flex-col gap-2">
      <h2 className="font-semibold">{t('notFound.title')}</h2>
      <p className="text-fg-muted">{t(body)}</p>
      {back && (
        <RouteLink to={back.to} look={(state) => linkStyles({ ...state, class: 'font-semibold' })}>
          {t(back.label)}
        </RouteLink>
      )}
    </section>
  );
}
