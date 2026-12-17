import type { ParseKeys } from 'i18next';
import { RotateCcw } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui/Card';
import { roundButton } from '../../shared/ui/CloseButton';
import { Switch } from '../../shared/ui/Switch';
import { AnimationPreview } from './AnimationPreview';
import { useAnimationPreview } from './use-animation-preview';
import { useAnimationSwitch } from './use-animation-switches';

export function AnimationsPage() {
  const { t } = useTranslation();
  const preview = useAnimationPreview();
  const opening = useAnimationSwitch('opening', preview.play);
  const yearChange = useAnimationSwitch('yearChange', preview.play);
  const reactions = useAnimationSwitch('reactions', preview.play);
  return (
    <main className="p-4">
      <Card as="section" className="gap-3">
        <AnimationPreview preview={preview} />
        {opening.isDisabled && (
          <p className="text-small text-fg-muted">{t('settings.animations.reduced')}</p>
        )}
        <AnimationSwitch
          toggle={opening}
          label="settings.animations.opening"
          replay="settings.animations.replayOpening"
        />
        <AnimationSwitch
          toggle={yearChange}
          label="settings.animations.yearChange"
          replay="settings.animations.replayYearChange"
        />
        <AnimationSwitch
          toggle={reactions}
          label="settings.animations.reactions"
          replay="settings.animations.replayReactions"
        />
      </Card>
    </main>
  );
}

interface AnimationSwitchProps {
  toggle: ReturnType<typeof useAnimationSwitch>;
  label: ParseKeys;
  replay: ParseKeys;
}

function AnimationSwitch({ toggle: { replay, ...toggle }, label, ...keys }: AnimationSwitchProps) {
  const { t } = useTranslation();
  return (
    <div className="flex items-center gap-1">
      <div className="min-w-0 flex-1">
        <Switch {...toggle}>{t(label)}</Switch>
      </div>
      <Button
        aria-label={t(keys.replay)}
        onPress={replay}
        className={(state) => roundButton({ ...state, class: 'text-accent' })}
      >
        <RotateCcw aria-hidden className="size-5" />
      </Button>
    </div>
  );
}
