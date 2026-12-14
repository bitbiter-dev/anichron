import { CalendarHeart, Images, Settings } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import sample from './glass-sample.webp';
import { knobStyles, pillStyles, tabRowStyles } from './pill';
import { toastStyles } from './Toast';

const tabs = [CalendarHeart, Images, Settings];

export function GlassPreview() {
  const { t } = useTranslation();
  return (
    <div
      aria-hidden
      data-testid="glass-preview"
      className="relative flex h-48 flex-col items-center justify-end gap-2 overflow-hidden rounded-field p-3"
    >
      <img src={sample} alt="" className="absolute inset-0 size-full object-cover" />
      <div className={toastStyles({ className: 'relative' })}>{t('settings.glass.sample')}</div>
      <div className={pillStyles({ className: 'relative' })}>
        <div className={tabRowStyles}>
          <span className={`${knobStyles} w-1/3`} />
          {tabs.map((Icon, place) => (
            <span key={place} className="relative flex flex-1 items-center justify-center text-fg">
              <Icon className="size-6" />
            </span>
          ))}
        </div>
      </div>
    </div>
  );
}
