import { useTranslation } from 'react-i18next';
import type { Memory } from '../../api/memories';
import { animationsOf } from '../../shared/animations';
import { type Flourish, useReactions } from '../../shared/reactions';
import { HideButton, ReactionToggle } from '../../shared/ui/ReactionIcons';
import { useSignedInUser } from '../../shared/use-user';
import type { Toggle } from './use-interactions';

interface MemoryActionsProps {
  interaction: Memory['interaction'];
  onToggle: (flag: Toggle) => (on: boolean) => void;
  onHide: (flourish: Flourish) => void;
}

export function MemoryActions(props: MemoryActionsProps) {
  return <>{useMemoryActions(props)}</>;
}

export function useMemoryActions({ interaction, onToggle, onHide }: MemoryActionsProps) {
  const { t } = useTranslation();
  const reactions = useReactions(animationsOf(useSignedInUser()).reactions);
  const { attachEye } = reactions;
  const toggle = (flag: Toggle) => (on: boolean) => {
    reactions.press(flag, on, onToggle(flag));
  };
  return [
    <ToggleAction
      key="starred"
      flag="starred"
      label={t('story.star')}
      interaction={interaction}
      reactions={reactions}
      onToggle={toggle}
    />,
    <ToggleAction
      key="liked"
      flag="liked"
      label={t('story.like')}
      interaction={interaction}
      reactions={reactions}
      onToggle={toggle}
    />,
    <HideButton
      key="hide"
      label={t('story.hide')}
      onPress={() => {
        onHide(reactions.hide);
      }}
      attach={attachEye}
    />,
  ];
}

interface ToggleActionProps extends Pick<MemoryActionsProps, 'interaction' | 'onToggle'> {
  flag: Toggle;
  label: string;
  reactions: ReturnType<typeof useReactions>;
}

function ToggleAction({ flag, label, interaction, reactions, onToggle }: ToggleActionProps) {
  return (
    <ReactionToggle
      reaction={flag}
      label={label}
      isSelected={interaction[flag]}
      onChange={onToggle(flag)}
      reacts={reactions.plays}
      attach={reactions.attachIcon[flag]}
    />
  );
}
