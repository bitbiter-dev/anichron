import { useTranslation } from 'react-i18next';
import type { badgesOf } from './users';

export function UserBadges({ badges }: { badges: ReturnType<typeof badgesOf> }) {
  const { t } = useTranslation();
  return badges.map((badge) => (
    <span key={badge} className="rounded-full border border-border px-2 text-small text-fg-muted">
      {t(badge)}
    </span>
  ));
}
