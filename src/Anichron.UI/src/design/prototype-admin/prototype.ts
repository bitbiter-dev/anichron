// PROTOTYPE, throwaway: Admin gets a look of its own (#1008).
// Subject: the back of the house of a family's photo server, the one part with no pictures.
// Audience: an admin on a phone who sees only counts. Job: "is everything running, and does
// anything need me?" at a glance, then the occasional deliberate act.
// Fixed by #1006: lagoon fill and ink, ink focus ring, neutral knob, no lines, no scroll bars.
// A: quiet bands. B: a status headline, and what needs you rises to the top.
// C: the library's shape, counts drawn as proportions.

export const variants = [
  { key: 'A', name: 'Quiet bands' },
  { key: 'B', name: 'Status headline' },
  { key: 'C', name: "Library's shape" },
] as const;
export type VariantKey = (typeof variants)[number]['key'];

export const screens = ['hub', 'users', 'user', 'new user', 'storage', 'work'] as const;
export type Screen = (typeof screens)[number];

export const situations = ['quiet', 'needs you', 'empty', 'loading'] as const;
export type Situation = (typeof situations)[number];

export const themes = ['both', 'light', 'dark'] as const;
export type Theme = (typeof themes)[number];

export interface State {
  variant: VariantKey;
  screen: Screen;
  situation: Situation;
  theme: Theme;
  panel: boolean;
}

function pick<T extends string>(values: readonly T[], raw: string | null, fallback: T): T {
  return values.find((value) => value === raw) ?? fallback;
}

function fromUrl(): State {
  const params = new URLSearchParams(location.search);
  return {
    variant: pick(
      variants.map(({ key }) => key),
      params.get('variant'),
      'A',
    ),
    screen: pick(screens, params.get('screen'), 'hub'),
    situation: pick(situations, params.get('situation'), 'needs you'),
    theme: pick(
      themes,
      params.get('theme'),
      matchMedia('(max-width: 820px)').matches ? 'light' : 'both',
    ),
    panel: true,
  };
}

let state: State = fromUrl();
const listeners = new Set<() => void>();

function set(next: Partial<State>) {
  state = { ...state, ...next };
  const { variant, screen, situation, theme } = state;
  history.replaceState(
    null,
    '',
    `?${new URLSearchParams({ variant, screen, situation, theme }).toString()}`,
  );
  listeners.forEach((listener) => {
    listener();
  });
}

export const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
};
export const getState = () => state;

function step<T>(values: readonly T[], current: T, by: number) {
  const at = values.indexOf(current);
  return values[(at + by + values.length) % values.length] ?? current;
}

export const store = {
  stepVariant: (by: 1 | -1) => {
    set({
      variant: step(
        variants.map(({ key }) => key),
        state.variant,
        by,
      ),
    });
  },
  setScreen: (screen: Screen) => {
    set({ screen });
  },
  setSituation: (situation: Situation) => {
    set({ situation });
  },
  setTheme: (theme: Theme) => {
    set({ theme });
  },
  setVariant: (variant: VariantKey) => {
    set({ variant });
  },
  togglePanel: () => {
    set({ panel: !state.panel });
  },
};

export function onArrowKey(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null;
  if (target?.closest('input, textarea, [contenteditable]')) return;
  if (event.key === 'ArrowRight') store.stepVariant(1);
  if (event.key === 'ArrowLeft') store.stepVariant(-1);
  if (event.key === 'ArrowDown') set({ screen: step(screens, state.screen, 1) });
  if (event.key === 'ArrowUp') set({ screen: step(screens, state.screen, -1) });
}

export const phoneThemes = (theme: Theme) =>
  theme === 'both' ? (['light', 'dark'] as const) : ([theme] as const);

// ---------- Mock data. Made-up names only. ----------

export type Tone = 'good' | 'rest' | 'bad';

export interface Folder {
  path: string;
  owner: string;
  count: number;
  disabled?: boolean;
  unserved?: boolean;
  stopping?: boolean;
}

export interface Person {
  name: string;
  email: string;
  marks: string[];
  disabled: boolean;
  folders: Folder[];
  count: number;
}

export interface Worker {
  name: string;
  tone: Tone;
  state: string;
  serves: string;
  detail: string;
}

export interface Item {
  id: string;
  kind: string;
  owner: string;
  tone: Tone;
  status: string;
  when: string;
  progress?: number;
  summary: string;
}

export interface Schedule {
  kind: string;
  every: string;
  last: string;
  warn?: boolean;
}

export interface Concern {
  text: string;
  detail: string;
  screen: Screen;
}

export interface World {
  people: Person[];
  workers: Worker[];
  active: Item[];
  finished: Item[];
  schedules: Schedule[];
  concerns: Concern[];
  total: number;
}

function folder(path: string, count: number, extra: Partial<Folder> = {}): Folder {
  const owner = path.split('/')[3] ?? '';
  return { path, owner, count, ...extra };
}

function person(name: string, email: string, folders: Folder[], extra: Partial<Person> = {}) {
  return {
    name,
    email,
    marks: [],
    disabled: false,
    folders,
    count: folders.reduce((sum, { count }) => sum + count, 0),
    ...extra,
  };
}

function quietPeople(): Person[] {
  return [
    person(
      'mira',
      'mira@example.org',
      [folder('/data/originals/mira/phone', 18_412), folder('/data/originals/mira/camera', 9_870)],
      { marks: ['You', 'Admin'] },
    ),
    person('alice', 'alice@example.org', [folder('/data/originals/alice', 12_305)], {
      marks: ['Admin'],
    }),
    person('jonas', 'jonas@example.org', [folder('/data/originals/jonas', 6_140)]),
    person('theo', 'theo@example.org', [folder('/data/originals/theo', 1_204)]),
  ];
}

function needyPeople(): Person[] {
  const [mira, alice] = quietPeople();
  return [
    mira as Person,
    alice as Person,
    person('jonas', 'jonas@example.org', [
      folder('/data/originals/jonas', 6_140),
      folder('/data/originals/jonas/scans', 0, { unserved: true }),
    ]),
    person(
      'theo',
      'theo@example.org',
      [folder('/data/originals/theo', 1_204, { disabled: true })],
      {
        marks: ['Disabled'],
        disabled: true,
      },
    ),
  ];
}

const quietWorkers: Worker[] = [
  { name: 'worker-mira', tone: 'good', state: 'Working', serves: 'mira', detail: 'Crawl for mira' },
  {
    name: 'worker-family',
    tone: 'rest',
    state: 'Idle',
    serves: 'All users',
    detail: 'Last seen 14:02',
  },
];

const needyWorkers: Worker[] = [
  quietWorkers[0] as Worker,
  quietWorkers[1] as Worker,
  {
    name: 'worker-jonas',
    tone: 'bad',
    state: 'Offline',
    serves: 'jonas',
    detail: 'Last seen 09:12',
  },
];

const quietActive: Item[] = [
  {
    id: 'a1',
    kind: 'Crawl',
    owner: 'mira',
    tone: 'good',
    status: 'Running',
    when: 'Started 14:31',
    progress: 0.62,
    summary: '1,204 of 1,940 files',
  },
  {
    id: 'a2',
    kind: 'Compact previews',
    owner: 'alice',
    tone: 'rest',
    status: 'Queued',
    when: 'Queued 14:33',
    summary: 'Waiting for a Worker',
  },
];

const quietFinished: Item[] = [
  {
    id: 'f1',
    kind: 'Burst detection',
    owner: 'mira',
    tone: 'good',
    status: 'Succeeded',
    when: 'Today 13:10',
    summary: '14 bursts found',
  },
  {
    id: 'f2',
    kind: 'Token cleanup',
    owner: 'Server',
    tone: 'good',
    status: 'Succeeded',
    when: 'Today 12:00',
    summary: '3 expired tokens removed',
  },
  {
    id: 'f3',
    kind: 'Crawl',
    owner: 'alice',
    tone: 'good',
    status: 'Succeeded',
    when: 'Today 11:42',
    summary: '22 new, 1 removed',
  },
];

const failedCrawl: Item = {
  id: 'f0',
  kind: 'Crawl',
  owner: 'jonas',
  tone: 'bad',
  status: 'Failed',
  when: 'Today 09:14',
  summary: 'The folder /data/originals/jonas/scans does not exist',
};

const quietSchedules: Schedule[] = [
  { kind: 'Crawl', every: 'Every hour', last: 'Last ran 14:00' },
  { kind: 'Proxy sweep', every: 'Every day', last: 'Last ran 03:00' },
  { kind: 'Token cleanup', every: 'Every day', last: 'Last ran 12:00' },
];

const needyConcerns: Concern[] = [
  { text: 'worker-jonas is offline', detail: 'Last seen 09:12', screen: 'work' },
  { text: 'A crawl for jonas failed', detail: 'The folder does not exist', screen: 'work' },
  { text: 'No Worker crawls jonas/scans', detail: 'Added today', screen: 'storage' },
];

function total(people: Person[]) {
  return people.reduce((sum, { count }) => sum + count, 0);
}

export function world(situation: Situation): World {
  if (situation === 'empty') {
    const people = [person('mira', 'mira@example.org', [], { marks: ['You', 'Admin'] })];
    return {
      people,
      workers: [],
      active: [],
      finished: [],
      schedules: quietSchedules,
      concerns: [],
      total: 0,
    };
  }
  if (situation === 'needs you') {
    const people = needyPeople();
    return {
      people,
      workers: needyWorkers,
      active: quietActive,
      finished: [failedCrawl, ...quietFinished],
      schedules: [
        { kind: 'Crawl', every: 'Every hour', last: 'jonas: not run since 09:00', warn: true },
        ...quietSchedules.slice(1),
      ],
      concerns: needyConcerns,
      total: total(people),
    };
  }
  const people = quietPeople();
  return {
    people,
    workers: quietWorkers,
    active: quietActive,
    finished: quietFinished,
    schedules: quietSchedules,
    concerns: [],
    total: total(people),
  };
}

// ---------- Derived words. ----------

const number = new Intl.NumberFormat('en');
export const count = (n: number) => number.format(n);

export function plural(n: number, one: string, other: string) {
  if (n === 0) return `No ${other}`;
  return `${count(n)} ${n === 1 ? one : other}`;
}

export function headline({ concerns, workers }: World) {
  if (workers.length === 0) return 'Nothing set up yet';
  if (concerns.length === 0) return 'All quiet';
  return concerns.length === 1 ? '1 thing needs you' : `${String(concerns.length)} things need you`;
}

export function subline({ workers, active }: World) {
  if (workers.length === 0) return 'Add a storage folder, then start a Worker for it.';
  const running = active.filter(({ status }) => status === 'Running').length;
  const working = workers.filter(({ tone }) => tone === 'good').length;
  return `${plural(workers.length, 'Worker', 'Workers')}, ${String(working)} working. ${plural(running, 'item', 'items')} running.`;
}

export function folders(w: World) {
  return w.people.flatMap((p) => p.folders);
}

export function sectionSummaries(w: World) {
  const offline = w.workers.filter(({ tone }) => tone === 'bad').length;
  const unserved = folders(w).filter(({ unserved }) => unserved).length;
  const running = w.active.filter(({ status }) => status === 'Running').length;
  return {
    users: { text: plural(w.people.length, 'person', 'people'), tone: 'rest' as Tone },
    storage: unserved
      ? { text: `${String(unserved)} not crawled`, tone: 'bad' as Tone }
      : { text: plural(folders(w).length, 'folder', 'folders'), tone: 'rest' as Tone },
    work: offline
      ? { text: `${String(offline)} Worker offline`, tone: 'bad' as Tone }
      : {
          text: running ? `${String(running)} running` : 'Nothing running',
          tone: running ? ('good' as Tone) : ('rest' as Tone),
        },
  };
}

export function share(part: number, whole: number) {
  return whole === 0 ? 0 : part / whole;
}

export function folderMarks(f: Folder) {
  const marks: [boolean | undefined, string][] = [
    [f.disabled, 'Disabled'],
    [f.unserved, 'No Worker crawls this folder'],
    [f.stopping, 'Stopping…'],
  ];
  return marks.filter(([on]) => on).map(([, text]) => text);
}

export function folderTone(f: Folder): Tone {
  if (f.unserved) return 'bad';
  return f.disabled ? 'rest' : 'good';
}

export function shortPath(path: string) {
  return path.replace('/data/originals/', '');
}

export function ownersOf(w: World) {
  return w.people.filter((p) => p.folders.length > 0);
}

export function needsFirst<T extends { tone: Tone }>(rows: T[], variant: VariantKey) {
  if (variant !== 'B') return rows;
  return [
    ...rows.filter(({ tone }) => tone === 'bad'),
    ...rows.filter(({ tone }) => tone !== 'bad'),
  ];
}

export function userTone(p: Person): Tone {
  if (p.folders.some(({ unserved }) => unserved)) return 'bad';
  return p.disabled ? 'rest' : 'good';
}

export function selectedUser(w: World): Person {
  return w.people.find(({ name }) => name === 'jonas') ?? (w.people[0] as Person);
}

export function userSentence(p: Person) {
  const role = p.marks.includes('Admin') ? 'Admin' : 'Member';
  if (p.folders.length === 0) return `${role}. No storage folder yet.`;
  return `${role}. ${plural(p.count, 'photo or video', 'photos and videos')} in ${plural(p.folders.length, 'folder', 'folders')}.`;
}

export function workSentence(w: World) {
  const failed = w.finished.filter(({ tone }) => tone === 'bad').length;
  const offline = w.workers.filter(({ tone }) => tone === 'bad').length;
  const parts = [
    offline ? plural(offline, 'Worker offline', 'Workers offline') : '',
    failed ? `${String(failed)} failed` : '',
  ].filter(Boolean);
  if (parts.length > 0) return parts.join(', ');
  const running = w.active.filter(({ status }) => status === 'Running').length;
  return running ? `${String(running)} running` : 'Nothing running';
}

export function panelTitle(variant: VariantKey) {
  const current = variants.find(({ key }) => key === variant);
  return `PROTOTYPE ${variant}: ${current?.name ?? ''}`;
}

export function needyFolder(p: Person) {
  const needy = p.folders.find((f) => folderTone(f) === 'bad');
  return needy && `No Worker crawls ${shortPath(needy.path)}`;
}

export function go(screen: Screen | undefined) {
  return (event: { preventDefault: () => void }) => {
    event.preventDefault();
    if (screen) set({ screen });
  };
}

const backs: Record<Screen, Screen | undefined> = {
  hub: undefined,
  users: 'hub',
  user: 'users',
  'new user': 'users',
  storage: 'hub',
  work: 'hub',
};

export const backOf = (screen: Screen) => backs[screen];

const titles: Record<Screen, string> = {
  hub: 'Admin',
  users: 'Users',
  user: 'jonas',
  'new user': 'New user',
  storage: 'Storage',
  work: 'Work items',
};

export function titleOf(screen: Screen, variant: VariantKey) {
  const ownHeading = screen === 'user' && variant !== 'A';
  return ownHeading ? '' : titles[screen];
}

export function libraryWords(total: number) {
  if (total === 0)
    return { big: 'An empty library', small: 'Photos show up here once a folder is crawled.' };
  return { big: count(total), small: 'photos and videos in the library' };
}
