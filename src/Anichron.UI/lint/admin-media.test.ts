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

async function refused(modules: string[]) {
  const broken = await violations(importing(modules), ['src/api', 'src/shared']);
  return modules.filter((_, index) =>
    broken.some(
      (line) =>
        line.startsWith(`admin-`) &&
        line.includes(`src/features/admin/planted-${String(index)}.tsx ->`),
    ),
  );
}

void test('an admin screen importing a media data call fails', async () => {
  const media = [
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
  assert.deepEqual(await refused(media), media);
});

void test('an admin screen importing a viewer or a tile fails', async () => {
  const views = [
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
  ];
  assert.deepEqual(await refused(views), views);
});

void test('an admin screen may import the admin data calls and the other base components', async () => {
  assert.deepEqual(
    await refused(['api/client', 'api/problem', 'api/users', 'api/work-items', 'shared/ui/Row']),
    [],
  );
});
