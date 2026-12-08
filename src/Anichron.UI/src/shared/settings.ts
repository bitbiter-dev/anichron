import type { Profile } from '../api/profile';
import type { Session, User } from '../api/session';
import type { Tabs } from '../api/tabs';

interface Account {
  session: Session;
  profile: Profile;
}

function writesTo(profile: Profile) {
  return {
    language: (language: string | null) => profile.setLanguage(language),
    storyYearTransitionEnabled: (enabled: boolean) => profile.setYearTransition(enabled),
  };
}

export type Setting = keyof ReturnType<typeof writesTo>;
type Writes = { [K in Setting]: (value: User[K]) => Promise<unknown> };

export type Settings = ReturnType<typeof createSettings>;

export function createSettings({ session, profile }: Account, tabs: Tabs) {
  const writes: Writes = writesTo(profile);
  return {
    async choose<K extends Setting>(key: K, value: User[K]) {
      await writes[key](value);
      const held = session.user();
      if (held) session.revise({ ...held, [key]: value });
      tabs.announce('settings-changed');
    },
    watch: () =>
      tabs.listen((message) => {
        if (message === 'settings-changed')
          profile.me().then(
            (user) => {
              session.revise(user);
            },
            () => undefined,
          );
      }),
  };
}
