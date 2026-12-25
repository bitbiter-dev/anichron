import assert from 'node:assert/strict';
import { test } from 'node:test';
import { violations } from './violations.ts';

const importing = (folder: string, modules: string[]) =>
  Object.fromEntries(
    modules.map((module, index) => [
      `${folder}/planted-${String(index)}.ts`,
      `import type * as Planted from '../../${module}';\nexport type Kept = typeof Planted;`,
    ]),
  );

async function refused(
  rule: string,
  modules: string[],
  folder = 'src/features/admin',
  others: Record<string, string> = {},
) {
  const files = { ...importing(folder, modules), ...others };
  const broken = await violations(files, ['src/api', 'src/shared']);
  return modules.filter((_, index) =>
    broken.some((line) => line.startsWith(`${rule}: ${folder}/planted-${String(index)}.ts ->`)),
  );
}

void test('an admin screen importing a media data call or the full client fails', async () => {
  const media = [
    'api/client',
    'api/assets',
    'api/bursts',
    'api/flashbacks',
    'api/hidden',
    'api/library',
    'api/media',
    'api/memories',
    'api/soft-deleted',
    'api/undated',
  ];
  assert.deepEqual(await refused('admin-calls-no-media', media), media);
});

void test('an admin screen importing from app/ fails', async () => {
  const app = ['app/planted-hook'];
  assert.deepEqual(
    await refused('admin-calls-no-media', app, 'src/features/admin', {
      'src/app/planted-hook.ts': 'export const planted = 1;',
    }),
    app,
  );
});

void test('an admin screen importing a viewer, a tile or a hook that calls for media fails', async () => {
  const views = [
    'shared/library-visit',
    'shared/media',
    'shared/ui/BlurhashCanvas',
    'shared/ui/BrowsingViewer',
    'shared/ui/DayCircle',
    'shared/ui/FlashbackCard',
    'shared/ui/ListViewer',
    'shared/ui/MemoryGrid',
    'shared/ui/MemoryImage',
    'shared/ui/PlayerControls',
    'shared/ui/PlayerDialog',
    'shared/ui/PopFrame',
    'shared/ui/ProxyImage',
    'shared/ui/SelectableTile',
    'shared/ui/ThumbnailLink',
    'shared/ui/Viewer',
    'shared/use-browsing',
    'shared/use-hidden-several',
    'shared/use-hide-toggle',
    'shared/use-recovering',
  ];
  assert.deepEqual(await refused('admin-shows-no-media', views), views);
});

void test('an admin screen may import the admin data calls and the other base components', async () => {
  const allowed = [
    'api/admin/client',
    'api/admin/users',
    'api/admin/work-items',
    'api/problem',
    'api/generated/limits',
    'shared/ui/Row',
  ];
  assert.deepEqual(await refused('admin-calls-no-media', allowed), []);
  assert.deepEqual(await refused('admin-shows-no-media', allowed), []);
});

void test('an admin data call importing another area or a shared module fails', async () => {
  const others = [
    'api/assets',
    'api/bursts',
    'api/client',
    'api/flashbacks',
    'api/hidden',
    'api/library',
    'api/media',
    'api/memories',
    'api/profile',
    'api/soft-deleted',
    'api/undated',
    'shared/use-browsing',
    'shared/library-visit',
  ];
  assert.deepEqual(await refused('admin-api-stays-admin', others, 'src/api/admin'), others);
});

void test('an admin data call may import its own area and what every call shares', async () => {
  const allowed = [
    'api/admin/users',
    'api/event-stream',
    'api/generated/limits',
    'api/generated/v1',
    'api/gone',
    'api/problem',
    'api/session',
  ];
  assert.deepEqual(await refused('admin-api-stays-admin', allowed, 'src/api/admin'), []);
});
