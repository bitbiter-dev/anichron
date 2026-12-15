import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { tv } from './tv';

const alertStyles = tv({ base: 'text-danger' });

interface AlertProps {
  message: ParseKeys | undefined;
  count?: number | undefined;
  className?: string;
}

export function Alert({ message, count, className }: AlertProps) {
  const { t } = useTranslation();
  return (
    <div role="alert" className={alertStyles({ class: className })}>
      {message && (
        <p key={`${message}:${String(count)}`} className="animate-rise">
          {t(message, { count })}
        </p>
      )}
    </div>
  );
}
