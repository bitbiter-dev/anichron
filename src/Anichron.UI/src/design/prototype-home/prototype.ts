// PROTOTYPE, throwaway: home row of flashback cards, each marked with its date.
// Round 4 (decided): an unseen recent day has a lagoon badge on its circle; a card's white
// date stays readable through a text shadow over a light scrim.
// Accent (decided): lagoon #00D4BE fills in both themes with dark text on them; accent text
// and the focus ring are deep lagoon #007B6D in light, lagoon in dark. The tab knob is neutral.
// Round 3: A marks an unseen recent day with a dot; the panel picks its place and colour.
// Question (round 2): which mark tells seen from unseen at a glance, and reads as a date?
// A: an amber date on the photo; a seen card turns grey. B: a date pill, solid accent when
// unseen, plain glass when seen. C (chosen): the big cards carry no seen mark; recent days
// keep the ring and nothing else. Recent days sit on a raised band.

export const variants = [
  { key: 'A', name: 'A mark on unseen recent days' },
  { key: 'B', name: 'Date pill, filled when new' },
  { key: 'C', name: 'Ring on recent days only' },
] as const;

export type VariantKey = (typeof variants)[number]['key'];

export const seenModes = ['unseen', 'mixed', 'seen'] as const;
export type SeenMode = (typeof seenModes)[number];

export const cardCounts = [1, 2, 4] as const;
export type CardCount = (typeof cardCounts)[number];

export const marks = ['badge'] as const;
export type Mark = (typeof marks)[number];

export const markColours = ['lagoon'] as const;
export type MarkColour = (typeof markColours)[number];

export const legibilities = ['shadow + scrim'] as const;
export type Legibility = (typeof legibilities)[number];

export const finishes = ['glossy', 'lifted', 'glow', 'flat'] as const;
export type Finish = (typeof finishes)[number];

export const separations = ['space', 'heading', 'band'] as const;
export type Separation = (typeof separations)[number];

export const saturations = [25, 50, 75] as const;
export type Saturation = (typeof saturations)[number];

export interface State {
  variant: VariantKey;
  seen: SeenMode;
  count: CardCount;
  saturation: Saturation;
  separation: Separation;
  mark: Mark;
  legibility: Legibility;
  finish: Finish;
  markColour: MarkColour;
  photos: string[];
  own: boolean;
}

const samplePhotos = [1015, 1036, 1043, 1050, 1069, 1080, 1084, 110, 1018, 1039].map(
  (id) => `https://picsum.photos/id/${String(id)}/600/800`,
);

function fromUrl(): Pick<State, 'variant' | 'seen' | 'count'> {
  const params = new URLSearchParams(location.search);
  const variant = variants.find(({ key }) => key === params.get('variant'))?.key ?? 'A';
  const seen = seenModes.find((mode) => mode === params.get('seen')) ?? 'mixed';
  const count = cardCounts.find((n) => String(n) === params.get('count')) ?? 2;
  return { variant, seen, count };
}

let state: State = {
  ...fromUrl(),
  saturation: 50,
  separation: 'band',
  mark: 'badge',
  markColour: 'lagoon',
  legibility: 'shadow + scrim',
  finish: 'glossy',
  photos: samplePhotos,
  own: false,
};
const listeners = new Set<() => void>();

function set(next: Partial<State>) {
  state = { ...state, ...next };
  const params = new URLSearchParams({
    variant: state.variant,
    seen: state.seen,
    count: String(state.count),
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

export const store = {
  subscribe(listener: () => void) {
    listeners.add(listener);
    return () => listeners.delete(listener);
  },
  get: () => state,
  step(by: 1 | -1) {
    const at = variants.findIndex(({ key }) => key === state.variant);
    set({ variant: variants[(at + by + variants.length) % variants.length]?.key ?? 'A' });
  },
  setSeen: (seen: SeenMode) => {
    set({ seen });
  },
  setCount: (count: CardCount) => {
    set({ count });
  },
  setSaturation: (saturation: Saturation) => {
    set({ saturation });
  },
  setSeparation: (separation: Separation) => {
    set({ separation });
  },
  setMark: (mark: Mark) => {
    set({ mark });
  },
  setMarkColour: (markColour: MarkColour) => {
    set({ markColour });
  },
  setFinish: (finish: Finish) => {
    set({ finish });
  },
  setLegibility: (legibility: Legibility) => {
    set({ legibility });
  },
  usePhotos(files: FileList | null) {
    const photos = [...(files ?? [])].map((file) => URL.createObjectURL(file));
    if (photos.length > 0) set({ photos, own: true });
  },
};

export function onArrowKey(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null;
  if (target?.closest('input, textarea, [contenteditable]')) return;
  if (event.key === 'ArrowRight') store.step(1);
  if (event.key === 'ArrowLeft') store.step(-1);
}

export interface Flashback {
  name: string;
  stamp: string;
  label: string;
  seen: boolean;
  photo: string;
}

const allCards = [
  { name: 'On This Day', stamp: '11 Dec 2021', label: 'On This Day, 5 years' },
  { name: 'November', stamp: 'Nov 2026', label: 'November 2026 recap' },
  { name: 'Autumn', stamp: 'Sep – Nov 2026', label: 'Autumn 2026 recap' },
  { name: 'Year', stamp: '2025', label: '2025 recap' },
];

const seenIn: Record<SeenMode, boolean[]> = {
  unseen: [false, false, false, false],
  mixed: [true, false, false, true],
  seen: [true, true, true, true],
};

export function cards({ seen, count, photos }: State): Flashback[] {
  return allCards.slice(0, count).map((card, at) => ({
    ...card,
    seen: seenIn[seen][at] ?? false,
    photo: photos[at % photos.length] ?? '',
  }));
}

export interface RecentDay {
  key: string;
  text: string;
  seen: boolean;
  photo: string;
}

export function recentDays({ seen, photos }: State): RecentDay[] {
  return [10, 9, 8, 7, 6, 5].map((day, at) => ({
    key: String(day),
    text: at === 0 ? 'Yesterday' : `${String(day)} Dec`,
    seen: seen === 'seen' || (seen === 'mixed' && at >= 2),
    photo: photos[(at + 4) % photos.length] ?? '',
  }));
}

export function markBrightness(image: HTMLImageElement) {
  const canvas = document.createElement('canvas');
  canvas.width = 1;
  canvas.height = 1;
  const context = canvas.getContext('2d');
  if (!context) return;
  const { naturalWidth: w, naturalHeight: h } = image;
  context.drawImage(image, w * 0.45, h * 0.8, w * 0.55, h * 0.2, 0, 0, 1, 1);
  const [r = 0, g = 0, b = 0] = context.getImageData(0, 0, 1, 1).data;
  const luminance = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255;
  image.parentElement?.toggleAttribute('data-bright', luminance > 0.5);
}
