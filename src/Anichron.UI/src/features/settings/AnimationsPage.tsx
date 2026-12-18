import { RotateCcw } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { effects, type Effect } from '../../shared/animations';
import { reducesMotion } from '../../shared/reduced-motion';
import { Card } from '../../shared/ui/Card';
import { roundButton } from '../../shared/ui/CloseButton';
import { Switch } from '../../shared/ui/Switch';
import { AnimationPreview } from './AnimationPreview';
import { useAnimationPreview } from './use-animation-preview';
import { useAnimationSwitch } from './use-animation-switches';

export function AnimationsPage() {
  const { t } = useTranslation();
  const preview = useAnimationPreview();
  return (
    <main className="p-4">
      <Card as="section" className="gap-3">
        <AnimationPreview preview={preview} />
        {reducesMotion() && (
          <p className="text-small text-fg-muted">{t('settings.animations.reduced')}</p>
        )}
        {effects().map((effect) => (
          <AnimationSwitch key={effect} effect={effect} play={preview.play} />
        ))}
      </Card>
    </main>
  );
}

interface AnimationSwitchProps {
  effect: Effect;
  play: ReturnType<typeof useAnimationPreview>['play'];
}

function AnimationSwitch({ effect, play }: AnimationSwitchProps) {
  const { t } = useTranslation();
  const { label, replayLabel, replay, ...toggle } = useAnimationSwitch(effect, play);
  return (
    <div className="flex items-center gap-1">
      <div className="min-w-0 flex-1">
        <Switch {...toggle}>{t(label)}</Switch>
      </div>
      <Button
        aria-label={t(replayLabel)}
        onPress={replay}
        className={(state) => roundButton({ ...state, class: 'text-accent' })}
      >
        <RotateCcw aria-hidden className="size-5" />
      </Button>
    </div>
  );
}
