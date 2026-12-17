import { useRouter } from '@tanstack/react-router';
import { effects, plays, settingOf, type Effect } from '../../shared/animations';
import { reducesMotion } from '../../shared/reduced-motion';
import { useSignedInUser } from '../../shared/use-user';

function textOf(effect: Effect) {
  return (
    {
      opening: {
        label: 'settings.animations.opening',
        replay: 'settings.animations.replayOpening',
        notSaved: 'settings.animations.openingNotSaved',
      },
      yearChange: {
        label: 'settings.animations.yearChange',
        replay: 'settings.animations.replayYearChange',
        notSaved: 'settings.animations.yearChangeNotSaved',
      },
      reactions: {
        label: 'settings.animations.reactions',
        replay: 'settings.animations.replayReactions',
        notSaved: 'settings.animations.reactionsNotSaved',
      },
    } as const
  )[effect];
}

export function useAnimationsSummary() {
  const user = useSignedInUser();
  const chosen = effects().map((effect) => user[settingOf(effect)]);
  if (chosen.every(Boolean)) return 'settings.animations.on';
  return chosen.some(Boolean) ? 'settings.animations.some' : 'settings.animations.off';
}

export function useAnimationSwitch(effect: Effect, play: (effect: Effect, plays: boolean) => void) {
  const { settings } = useRouter().options.context;
  const setting = settingOf(effect);
  const { label, replay, notSaved } = textOf(effect);
  const enabled = useSignedInUser()[setting];
  return {
    label,
    replayLabel: replay,
    isSelected: enabled,
    isDisabled: reducesMotion(),
    onChange: (chosen: boolean) => {
      play(effect, plays(chosen));
      void settings.choose(setting, chosen, notSaved);
    },
    replay: () => {
      play(effect, plays(enabled));
    },
  };
}
