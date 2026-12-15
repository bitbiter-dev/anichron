import { useTranslation } from 'react-i18next';
import type { badgesOf } from './users';

export function Marks({ badges }: { badges: ReturnType<typeof badgesOf> }) {
  const { t } = useTranslation();
  if (badges.length === 0) return null;
  return (
    <span className="truncate text-small font-normal text-fg-muted">
      {badges.map((badge) => t(badge)).join(', ')}
    </span>
  );
}
