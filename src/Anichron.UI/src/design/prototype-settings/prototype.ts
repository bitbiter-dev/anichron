// PROTOTYPE, throwaway: Settings gets a look of its own (#1007), under #1006's lagoon look.
// Question (round 1): which direction gives Settings its own look, calmly?
// A: quiet sheet. No cards; each group on a raised band, an account header, values and counts in
// the rows. B: library first. Hidden, Removed and Undated as small photo stacks with counts
// (Hidden blurred), preferences below. C: appearance preview. A live mini card and bottom bar
// above the theme switch, where #970's Glass would sit.
// Round 2: B wins, with the account above the library; groups sit on glassy bands.
// Round 3: people come mostly for the library (Hidden, then Undated, Removed); preferences are
// set once. So no account header or avatar: the account sits at the bottom with its name; the
// preferences fold into one Appearance row with its own screen; Undated and Removed get a
// lagoon badge when something new arrived.
// Round 4: a greeting instead of the title; the account behind a round button; Install moves
// out of the settings rows (a hint at the bottom, or into the account menu).
// Round 5 (decided: greeting without the name, Install as a hint at the bottom): the account
// button is bigger and reads as pressable; its menu is a centred dialog.
// Round 6 (decided: plain bands, faint backdrop, sliding theme switch, greeting with the name,
// account behind a button, Install as a hint, badge on new): the account button also beside the
// bottom bar, in the return button's slot; a calmer account dialog; more faint backdrops; an
// empty list only says it is empty.
// Round 7 (decided: the diagonal backdrop): Appearance is back inline; Install centred near the
// bar; the account dialog sits low; glassy bands get a stronger tint and crisp edges.
// Round 8 (decided: glassy bands, the account button beside the bar, raised): each list says
// what it holds, below its title or behind an info button; the library stacks get icons.
// Round 9 (decided: no icons on the stacks; the description behind an info button): the info
// button sits right after the title; an empty list says so in the middle of the screen.
// Round 11 (all decided; #1007 holds them): the bottom bar's tabs switch between a stand-in
// Today and Settings, so the account button pops into the bar's slot as the return button does.
// Panel axes fold in #987 (the theme switch slides) and #991 (a tinted backdrop).

export const variants = [
  { key: 'A', name: 'Quiet sheet' },
  { key: 'B', name: 'Library first' },
  { key: 'C', name: 'Appearance preview' },
] as const;
export type VariantKey = (typeof variants)[number]['key'];

export const screens = [
  'today',
  'settings',
  'appearance',
  'hidden',
  'removed',
  'undated',
  'password',
] as const;
export type Screen = (typeof screens)[number];

export const themeModes = ['both', 'light', 'dark'] as const;
export type ThemeMode = (typeof themeModes)[number];

export const slides = ['slide', 'recolour'] as const;
export type Slide = (typeof slides)[number];

export const backdrops = [
  'none',
  'faint',
  'diagonal',
  'ribbons',
  'horizon',
  'corner',
  'glow',
] as const;
export type Backdrop = (typeof backdrops)[number];

export const groupings = ['glassy band', 'band', 'inset', 'glass'] as const;
export type Grouping = (typeof groupings)[number];

export const lists = ['filled', 'empty'] as const;
export type List = (typeof lists)[number];

export const news = ['new', 'none'] as const;
export type News = (typeof news)[number];

export const headings = ['greeting', 'with name', 'long name', 'Settings'] as const;
export type Heading = (typeof headings)[number];

export const accounts = ['button', 'footer'] as const;
export type AccountPlace = (typeof accounts)[number];

export const installs = ['hint', 'menu'] as const;
export type InstallPlace = (typeof installs)[number];

export function greeting(hour = new Date().getHours()) {
  if (hour < 5 || hour >= 18) return 'Good evening';
  return hour < 12 ? 'Good morning' : 'Good afternoon';
}

export function headline(heading: Heading) {
  const names = { greeting: '', 'with name': ', mira', 'long name': ', Maximiliane-Annabelle' };
  return heading === 'Settings' ? 'Settings' : `${greeting()}${names[heading]}`;
}

export const buttonPlaces = ['top', 'bottom'] as const;
export type ButtonPlace = (typeof buttonPlaces)[number];

export const buttonLooks = ['raised', 'tinted', 'chevron'] as const;
export type ButtonLook = (typeof buttonLooks)[number];

export const abouts = ['below', 'info'] as const;
export type About = (typeof abouts)[number];

export const iconPlaces = ['label', 'photo', 'none'] as const;
export type IconPlace = (typeof iconPlaces)[number];

export interface State {
  variant: VariantKey;
  screen: Screen;
  themeMode: ThemeMode;
  slide: Slide;
  backdrop: Backdrop;
  grouping: Grouping;
  list: List;
  news: News;
  heading: Heading;
  account: AccountPlace;
  install: InstallPlace;
  buttonLook: ButtonLook;
  buttonPlace: ButtonPlace;
  about: About;
  icons: IconPlace;
  panelOpen: boolean;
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
      'B',
    ),
    screen: pick(screens, params.get('screen'), 'settings'),
    themeMode: pick(themeModes, params.get('theme'), innerWidth < 840 ? 'light' : 'both'),
    slide: pick(slides, params.get('slide'), 'slide'),
    backdrop: pick(backdrops, params.get('backdrop'), 'diagonal'),
    grouping: pick(groupings, params.get('groups'), 'glassy band'),
    list: pick(lists, params.get('list'), 'filled'),
    news: pick(news, params.get('new'), 'new'),
    heading: pick(headings, params.get('heading'), 'with name'),
    account: pick(accounts, params.get('account'), 'button'),
    install: pick(installs, params.get('install'), 'hint'),
    buttonLook: pick(buttonLooks, params.get('button'), 'raised'),
    buttonPlace: pick(buttonPlaces, params.get('place'), 'bottom'),
    about: pick(abouts, params.get('about'), 'info'),
    icons: pick(iconPlaces, params.get('icons'), 'none'),
    panelOpen: (params.get('panel') ?? (innerWidth < 840 ? 'closed' : 'open')) === 'open',
  };
}

let state = fromUrl();
const listeners = new Set<() => void>();

export function set(next: Partial<State>) {
  state = { ...state, ...next };
  const params = new URLSearchParams({
    variant: state.variant,
    screen: state.screen,
    theme: state.themeMode,
    slide: state.slide,
    backdrop: state.backdrop,
    groups: state.grouping,
    list: state.list,
    new: state.news,
    heading: state.heading,
    account: state.account,
    install: state.install,
    button: state.buttonLook,
    place: state.buttonPlace,
    about: state.about,
    icons: state.icons,
    panel: state.panelOpen ? 'open' : 'closed',
  });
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

export function step(by: 1 | -1) {
  const at = variants.findIndex(({ key }) => key === state.variant);
  set({ variant: variants[(at + by + variants.length) % variants.length]?.key ?? 'A' });
}

export function onArrowKey(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null;
  if (target?.closest('input, textarea, [contenteditable]')) return;
  if (event.key === 'ArrowRight') step(1);
  if (event.key === 'ArrowLeft') step(-1);
}

export const photos = [1015, 1036, 1043, 1050, 1069, 1080, 1084, 110, 1018, 1039, 1044, 1047].map(
  (id) => `https://picsum.photos/id/${String(id)}/400/400`,
);

export interface Shelf {
  screen: Exclude<Screen, 'today' | 'settings' | 'appearance' | 'password'>;
  title: string;
  short: string;
  count: number;
  about: string;
  photos: string[];
  blurred: boolean;
  fresh: boolean;
}

export const shelves: Shelf[] = [
  {
    screen: 'hidden',
    title: 'Hidden memories',
    short: 'Hidden',
    count: 24,
    about: 'What you hide in a story is kept here, out of every story. Open one to unhide it.',
    photos: photos.slice(0, 3),
    blurred: true,
    fresh: false,
  },
  {
    screen: 'removed',
    title: 'Removed memories',
    short: 'Removed',
    count: 3,
    about:
      'Their file is gone from your storage, or another file replaced it. If the file comes back, so does the memory, with its stars and likes. Forget lets one go for good.',
    photos: photos.slice(3, 6),
    blurred: false,
    fresh: true,
  },
  {
    screen: 'undated',
    title: 'Undated',
    short: 'Undated',
    count: 112,
    about:
      "Their files don't say when they were taken, so no day can show them. Hide what you don't want to keep seeing here.",
    photos: photos.slice(6, 9),
    blurred: false,
    fresh: true,
  },
];

export const shelfOf = (screen: Screen) => shelves.find((shelf) => shelf.screen === screen);

export const themeChoices = ['system', 'light', 'dark'] as const;
export type ThemeChoice = (typeof themeChoices)[number];

export const languages = ['System (English)', 'English', 'Deutsch', 'Deutsch (Schweiz)'] as const;

export function knob(chosen: number, of: number) {
  return {
    width: `calc((100% - 0.5rem) / ${String(of)})`,
    transform: `translateX(${String(chosen * 100)}%)`,
  };
}
