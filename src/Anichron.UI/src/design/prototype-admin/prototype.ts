// PROTOTYPE, throwaway: Admin gets a look of its own (#1008).
// Subject: the back of the house of a family's photo server, the one part with no pictures.
// Audience: an admin on a phone who sees only counts. Job: "is everything running, and does
// anything need me?" at a glance, then the occasional deliberate act.
// Round 1 (decided): C, the library's shape. Counts are drawn as proportions.
// Round 2: C in the language of #1006 and #1007. One tonal accent (deep lagoon fill with white
// text in light, lagoon with dark text in dark), the ink focus ring, the neutral knob; Settings'
// diagonal backdrop and glassy bands; the return button in the bar's slot; a list's title line
// with an info bubble and its count; pill actions of one shape; "Nothing here yet." centred.
// Round 3 (decided): users and Workers live only on the hub. No Users screen; Work items keeps
// the queue, schedules and history. The hub shows four people, one plain bar each, and folds
// the rest.
// Round 4 (decided): the people band is settled. Workers sit on top of the hub as one summary of
// every state (an offline one turns only its own count red) that opens a Workers overview.
// Storage folds each owner's folders like the people; a folder fits one line with icon actions.
// Round 5 (decided): the Workers' heading counts them. Storage is a band on the hub like the
// people, folded at first; each row is the user, the folder and its count; Edit selects rows as
// Removed does, with Disable and Remove. Work items join the Workers overview, so the hub has no
// section rows and there is no Storage or Work items screen.
// Round 6 (decided): every Admin list shows four, then one row with Show all and, where the list
// has one, its create action on the right. A storage row swipes left, as in Mail, to Disable or
// Remove one folder; no Edit and no selection. Work items' Queue work sits on Active's row.
// Round 7 (decided): the headline is the library's size. Schedules say they count for every
// Worker alike.
// Round 8 (decided): a person's storage folders live on their user screen, as a band that swipes
// to Disable or Remove, with Add folder. The hub has no Storage band; a person with a folder
// problem shows it in red on their row instead of the count. The hub shows six people.
// Round 9: the user screen gets a header (initial, name, email, role, their share of the
// library), folders relative to the person's root with a calm Not crawled, Admin and Disabled
// on one row, and its actions at the bottom within reach, as every screen's actions.
// Question: do a band's rows alternate a faint tint?

export const screens = ['hub', 'workers', 'user', 'new user'] as const;
export type Screen = (typeof screens)[number];

export const situations = ['quiet', 'needs you', 'empty', 'loading'] as const;
export type Situation = (typeof situations)[number];

export const themes = ['both', 'light', 'dark'] as const;
export const rowLooks = ['plain', 'alternating'] as const;
export type RowLook = (typeof rowLooks)[number];
export type Theme = (typeof themes)[number];

export interface State {
  screen: Screen;
  situation: Situation;
  theme: Theme;
  panel: boolean;
  rows: RowLook;
}

function pick<T extends string>(values: readonly T[], raw: string | null, fallback: T): T {
  return values.find((value) => value === raw) ?? fallback;
}

function fromUrl(): State {
  const params = new URLSearchParams(location.search);
  const narrow = matchMedia('(max-width: 820px)').matches;
  return {
    screen: pick(screens, params.get('screen'), 'hub'),
    situation: pick(situations, params.get('situation'), 'needs you'),
    theme: pick(themes, params.get('theme'), narrow ? 'light' : 'both'),
    panel: !narrow,
    rows: pick(rowLooks, params.get('rows'), 'alternating'),
  };
}

let state: State = fromUrl();
const listeners = new Set<() => void>();

function set(next: Partial<State>) {
  state = { ...state, ...next };
  const { screen, situation, theme, rows } = state;
  const params = new URLSearchParams({ screen, situation, theme, rows });
  history.replaceState(null, '', `?${params.toString()}`);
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
  setScreen: (screen: Screen) => {
    set({ screen });
  },
  setSituation: (situation: Situation) => {
    set({ situation });
  },
  setTheme: (theme: Theme) => {
    set({ theme });
  },
  setRows: (rows: RowLook) => {
    set({ rows });
  },
  togglePanel: () => {
    set({ panel: !state.panel });
  },
};

export function onArrowKey(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null;
  if (target?.closest('input, textarea, [contenteditable]')) return;
  if (event.key === 'ArrowDown') set({ screen: step(screens, state.screen, 1) });
  if (event.key === 'ArrowUp') set({ screen: step(screens, state.screen, -1) });
}

export const phoneThemes = (theme: Theme) =>
  theme === 'both' ? (['light', 'dark'] as const) : ([theme] as const);

export const panelTitle = 'PROTOTYPE: Admin, C';

export function go(screen: Screen | undefined) {
  return (event?: { preventDefault: () => void }) => {
    event?.preventDefault();
    if (screen) set({ screen });
  };
}

const backs: Record<Screen, Screen | undefined> = {
  hub: undefined,
  workers: 'hub',
  user: 'hub',
  'new user': 'hub',
};

export const backOf = (screen: Screen) => backs[screen];

// ---------- Mock data. Made-up names only. ----------

export type Tone = 'good' | 'rest' | 'bad';

export interface Folder {
  path: string;
  count: number;
  disabled?: boolean;
  unserved?: boolean;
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
  return { path, count, ...extra };
}

function person(name: string, folders: Folder[], extra: Partial<Person> = {}): Person {
  return {
    name,
    email: `${name}@example.org`,
    marks: [],
    disabled: false,
    folders,
    count: folders.reduce((sum, { count }) => sum + count, 0),
    ...extra,
  };
}

function mira() {
  return person(
    'mira',
    [folder('/data/originals/mira/phone', 18_412), folder('/data/originals/mira/camera', 9_870)],
    { marks: ['You', 'Admin'] },
  );
}

function quietPeople(): Person[] {
  return [
    mira(),
    person('alice', [folder('/data/originals/alice', 12_305)], { marks: ['Admin'] }),
    person('jonas', [folder('/data/originals/jonas', 6_140)]),
    person('theo', [folder('/data/originals/theo', 1_204)]),
    person('noor', [folder('/data/originals/noor', 3_480)]),
    person('lev', [folder('/data/originals/lev', 820)]),
    person('ines', [folder('/data/originals/ines', 2_310)]),
    person('kai', [folder('/data/originals/kai', 412)]),
  ];
}

function needyPeople(): Person[] {
  const [first, alice, , , noor, lev, ines, kai] = quietPeople();
  return [
    first as Person,
    alice as Person,
    person('jonas', [
      folder('/data/originals/jonas', 6_140),
      folder('/data/originals/jonas/scans', 0, { unserved: true }),
    ]),
    person('theo', [folder('/data/originals/theo', 1_204, { disabled: true })], {
      marks: ['Disabled'],
      disabled: true,
    }),
    noor as Person,
    lev as Person,
    ines as Person,
    kai as Person,
  ];
}

const quietWorkers: Worker[] = [
  { name: 'worker-mira', tone: 'good', state: 'Working', detail: 'Crawl for mira' },
  { name: 'worker-family', tone: 'rest', state: 'Idle', detail: 'Serves all users' },
];

const needyWorkers: Worker[] = [
  ...quietWorkers,
  { name: 'worker-jonas', tone: 'bad', state: 'Offline', detail: 'Last seen 09:12. Restart it.' },
];

const active: Item[] = [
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

const finished: Item[] = [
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
    owner: 'the server',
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
  {
    id: 'f4',
    kind: 'Proxy sweep',
    owner: 'the server',
    tone: 'good',
    status: 'Succeeded',
    when: 'Today 03:00',
    summary: '12 orphaned previews deleted',
  },
  {
    id: 'f5',
    kind: 'Compact previews',
    owner: 'noor',
    tone: 'rest',
    status: 'Cancelled',
    when: 'Yesterday 22:40',
    summary: 'Cancelled by mira',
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

const schedules: Schedule[] = [
  { kind: 'Crawl', every: 'Every hour', last: 'Last ran 14:00' },
  { kind: 'Proxy sweep', every: 'Every day', last: 'Last ran 03:00' },
  { kind: 'Token cleanup', every: 'Every day', last: 'Last ran 12:00' },
];

const concerns: Concern[] = [
  { text: 'worker-jonas is offline', detail: 'Last seen 09:12. Restart it.', screen: 'workers' },
  { text: 'A crawl for jonas failed', detail: 'The folder does not exist', screen: 'workers' },
  { text: 'No Worker crawls jonas/scans', detail: 'Added today', screen: 'user' },
];

function totalOf(people: Person[]) {
  return people.reduce((sum, { count }) => sum + count, 0);
}

export function world(situation: Situation): World {
  if (situation === 'empty') {
    const people = [person('mira', [], { marks: ['You', 'Admin'] })];
    return { people, workers: [], active: [], finished: [], schedules, concerns: [], total: 0 };
  }
  if (situation === 'needs you') {
    const people = needyPeople();
    return {
      people,
      workers: needyWorkers,
      active,
      finished: [failedCrawl, ...finished],
      schedules: [
        { kind: 'Crawl', every: 'Every hour', last: 'jonas: not run since 09:00', warn: true },
        ...schedules.slice(1),
      ],
      concerns,
      total: totalOf(people),
    };
  }
  const people = quietPeople();
  return {
    people,
    workers: quietWorkers,
    active,
    finished,
    schedules,
    concerns: [],
    total: totalOf(people),
  };
}

// ---------- Derived words. ----------

const numbers = new Intl.NumberFormat('en');
export const count = (n: number) => numbers.format(n);

export function plural(n: number, one: string, other: string) {
  if (n === 0) return `No ${other}`;
  return `${count(n)} ${n === 1 ? one : other}`;
}

export function libraryLine(total: number) {
  if (total === 0) return 'An empty library';
  return `${count(total)} photos and videos`;
}

export function folders(w: World) {
  return w.people.flatMap((p) => p.folders);
}

export function share(part: number, whole: number) {
  return whole === 0 ? 0 : part / whole;
}

export function folderMark(f: Folder) {
  if (f.unserved) return 'Not crawled';
  return f.disabled ? 'Disabled' : undefined;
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

export function selectedUser(w: World): Person {
  return w.people.find(({ name }) => name === 'jonas') ?? (w.people[0] as Person);
}

export const about = {
  storage:
    'The folders Anichron crawls for each person. Disabling one hides its photos and videos until you enable it again. The files themselves are never touched.',
  schedules:
    'Every schedule counts for every Worker alike: a crawl every hour means each Worker crawls its own folders every hour.',
  workers:
    'The Workers crawl folders, make previews and clean up. One that stays offline needs a restart.',
  work: 'What the Workers do: crawl folders, make previews, clean up. A Worker that stays offline needs a restart.',
};

export const shownFirst = 4;
export const shownPeople = 6;

export function firstOf<T>(items: T[], open: boolean, first = shownFirst) {
  return open ? items : items.slice(0, first);
}

export function hiddenOf(items: unknown[], first = shownFirst) {
  return Math.max(0, items.length - first);
}

export function personMark(p: Person) {
  const unserved = p.folders.filter((f) => f.unserved).length;
  if (unserved) return { text: `${String(unserved)} not crawled`, tone: 'bad' as Tone };
  return { text: count(p.count), tone: 'rest' as Tone };
}

export const swipeReveal = 176;

export function swipeOffset(base: number, dx: number) {
  return Math.min(0, Math.max(-swipeReveal, base + dx));
}

export function settlesOpen(offset: number) {
  return offset < -swipeReveal / 2;
}

export function personParts(p: Person) {
  return [{ key: p.name, n: p.count, ...(p.disabled && { tone: 'rest' as const }) }];
}

export function workerStates(workers: Worker[]) {
  const states = [
    { tone: 'good' as Tone, word: 'working' },
    { tone: 'rest' as Tone, word: 'idle' },
    { tone: 'bad' as Tone, word: 'offline' },
  ];
  return states
    .map(({ tone, word }) => ({
      tone,
      text: `${String(workers.filter((wk) => wk.tone === tone).length)} ${word}`,
    }))
    .filter(({ text }) => !text.startsWith('0 '));
}

export function ownerMark(p: Person) {
  const unserved = p.folders.filter((f) => f.unserved).length;
  if (unserved) return { text: `${String(unserved)} not crawled`, tone: 'bad' as Tone };
  return { text: plural(p.folders.length, 'folder', 'folders'), tone: 'rest' as Tone };
}

export interface StorageRow {
  key: string;
  path: string;
  folder: Folder;
}

export function storageRows(p: Person): StorageRow[] {
  return p.folders.map((f) => ({ key: f.path, path: relativePath(p, f.path), folder: f }));
}

export function rootOf(p: Person) {
  return `/data/originals/${p.name}`;
}

export function relativePath(p: Person, path: string) {
  const rest = path.slice(rootOf(p).length);
  return rest === '' ? '/' : rest;
}

export function initialOf(p: Person) {
  return p.name.slice(0, 1).toUpperCase();
}

export function roleOf(p: Person) {
  const role = p.marks.includes('Admin') ? 'Admin' : 'Member';
  return p.disabled ? `${role}, disabled` : role;
}

export function shareLine(p: Person, total: number) {
  const percent = Math.round(share(p.count, total) * 100);
  return `${percent < 1 ? 'Under 1' : String(percent)}% of the library`;
}
