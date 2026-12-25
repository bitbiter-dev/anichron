import assert from 'node:assert/strict';
import { test } from 'node:test';
import { violations } from './violations.ts';

const importing = (modules: string[]) =>
  Object.fromEntries(
    modules.map((module, index) => [
      `src/features/admin/planted-${String(index)}.tsx`,
      `import type * as Planted from '../../${module}';\nexport type Kept = typeof Planted;`,
    ]),
  );

async function refused(rule: string, modules: string[]) {
  const broken = await violations(importing(modules), ['src/api', 'src/shared']);
  return modules.filter((_, index) =>
    broken.some((line) =>
      line.startsWith(`${rule}: src/features/admin/planted-${String(index)}.tsx ->`),
    ),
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
    'shared/use-hidden-several',
    'shared/use-hide-toggle',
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
