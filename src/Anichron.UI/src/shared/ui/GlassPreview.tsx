import { CalendarHeart, Images, Settings } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import sample from './glass-sample.webp';
import { knobAt } from './knob-place';
import { barIcon, Pill, tabLook } from './Pill';
import { toastMessageStyles, toastStyles } from './Toast';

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
      <div className={toastStyles({ className: 'relative' })}>
        <span className={toastMessageStyles}>{t('settings.glass.sample')}</span>
      </div>
      <Pill knob={knobAt(tabs.length, 0)} className="relative">
        {tabs.map((Icon, place) => (
          <span key={place} className={tabLook}>
            <Icon className={barIcon} />
          </span>
        ))}
      </Pill>
    </div>
  );
}
