import { RotateCcw } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui/Card';
import { roundButton } from '../../shared/ui/CloseButton';
import { Switch } from '../../shared/ui/Switch';
import { AnimationPreview } from './AnimationPreview';
import { useAnimationPreview } from './use-animation-preview';
import { useYearChangeSwitch } from './use-year-change-switch';

export function AnimationsPage() {
  const { t } = useTranslation();
  const preview = useAnimationPreview();
  const { replay, ...yearChange } = useYearChangeSwitch(preview.play);
  return (
    <main className="p-4">
      <Card as="section" className="gap-3">
        <AnimationPreview preview={preview} />
        {yearChange.isDisabled && (
          <p className="text-small text-fg-muted">{t('settings.animations.reduced')}</p>
        )}
        <div className="flex items-center gap-1">
          <div className="min-w-0 flex-1">
            <Switch {...yearChange}>{t('settings.animations.yearChange')}</Switch>
          </div>
          <Button
            aria-label={t('settings.animations.replayYearChange')}
            onPress={replay}
            className={`${roundButton} text-accent`}
          >
            <RotateCcw aria-hidden className="size-5" />
          </Button>
        </div>
      </Card>
    </main>
  );
}
