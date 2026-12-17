import type { ParseKeys } from 'i18next';
import type { Glass, Profile } from '../api/profile';
import type { Session, User } from '../api/session';
import type { Tabs } from '../api/tabs';
import { actionFailure } from './messages';
import type { Toasts } from './toasts';

interface Account {
  session: Session;
  profile: Profile;
}

function writesTo(profile: Profile) {
  return {
    language: (language: string | null) => profile.setLanguage(language),
    storyOpeningEnabled: (enabled: boolean) => profile.setOpening(enabled),
    storyReactionsEnabled: (enabled: boolean) => profile.setReactions(enabled),
    storyYearChangeEnabled: (enabled: boolean) => profile.setYearChange(enabled),
    glass: (glass: Glass | null) => profile.setGlass(glass),
  };
}

export type Setting = keyof ReturnType<typeof writesTo>;
type Writes = { [K in Setting]: (value: User[K]) => Promise<unknown> };

export type Settings = ReturnType<typeof createSettings>;

export function createSettings({ session, profile }: Account, tabs: Tabs, toasts: Toasts) {
  const writes: Writes = writesTo(profile);
  async function write<K extends Setting>(key: K, value: User[K]) {
    await writes[key](value);
    const held = session.user();
    if (held) session.revise({ ...held, [key]: value });
    tabs.announce('settings-changed');
  }
  return {
    choose<K extends Setting>(key: K, value: User[K], failed: ParseKeys): Promise<void> {
      return write(key, value).catch((error: unknown) => {
        toasts.show({ message: actionFailure(error, failed) });
      });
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
