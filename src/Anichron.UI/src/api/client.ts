import createClient from 'openapi-fetch';
import { createAssets, type Assets } from './assets';
import { createBursts, type Bursts } from './bursts';
import { showsCompactPreviews, type Display } from './display';
import { createFlashbacks, type Flashbacks } from './flashbacks';
import type { paths } from './generated/v1';
import { createHidden, type Hidden } from './hidden';
import { createMedia, type Media, type ObjectUrls } from './media';
import { createShowMemories } from './memories';
import { createPreferences, type Preferences } from './preferences';
import { createProfile, type Profile } from './profile';
import { createSession, type Session } from './session';
import { createSoftDeleted, type SoftDeleted } from './soft-deleted';
import { createStorageConfigs, type StorageConfigs } from './storage-configs';
import type { Tabs } from './tabs';
import { createUsers, type Users } from './users';
import { createWorkers, type Workers } from './workers';
import { createWorkItems, type WorkItems } from './work-items';
import { createWorkSchedules, type WorkSchedules } from './work-schedules';

export interface ApiClient {
  session: Session;
  flashbacks: Flashbacks;
  assets: Assets;
  bursts: Bursts;
  hidden: Hidden;
  softDeleted: SoftDeleted;
  media: Media;
  workItems: WorkItems;
  storageConfigs: StorageConfigs;
  workers: Workers;
  workSchedules: WorkSchedules;
  users: Users;
  preferences: Preferences;
  profile: Profile;
}

export function createApiClient(tabs: Tabs, display: Display, objectUrls?: ObjectUrls): ApiClient {
  const client = createClient<paths>({ baseUrl: location.origin });
  const { session, authorized } = createSession(client, tabs);
  const show = createShowMemories(showsCompactPreviews(display));
  return {
    session,
    flashbacks: createFlashbacks(client, authorized, show, session),
    assets: createAssets(client, authorized),
    bursts: createBursts(client, authorized, show),
    hidden: createHidden(client, authorized, show),
    softDeleted: createSoftDeleted(client, authorized, show, session),
    media: createMedia(() => session.renewMedia(), objectUrls),
    workItems: createWorkItems(client, authorized),
    storageConfigs: createStorageConfigs(client, authorized),
    workers: createWorkers(client, authorized),
    workSchedules: createWorkSchedules(client, authorized),
    users: createUsers(client, authorized),
    preferences: createPreferences(client, authorized),
    profile: createProfile(client, authorized),
  };
}
