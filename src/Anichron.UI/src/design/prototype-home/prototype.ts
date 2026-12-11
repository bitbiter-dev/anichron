// PROTOTYPE, throwaway: home row of flashback cards with a camera date stamp.
// Question: does the stamp earn its place over real photos, on the peeking row?
// A: stamp burned into the photo's corner. B: stamp in a dark LCD window under the card.
// C: today's look (no stamp, greyed seen pictures, neon ring) at the new card size.

export const variants = [
  { key: 'A', name: 'Stamp on the photo' },
  { key: 'B', name: 'Stamp in an LCD window' },
  { key: 'C', name: "Today's look, new size" },
] as const;

export type VariantKey = (typeof variants)[number]['key'];

export const seenModes = ['unseen', 'mixed', 'seen'] as const;
export type SeenMode = (typeof seenModes)[number];

export const cardCounts = [1, 2, 4] as const;
export type CardCount = (typeof cardCounts)[number];

export interface State {
  variant: VariantKey;
  seen: SeenMode;
  count: CardCount;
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

let state: State = { ...fromUrl(), photos: samplePhotos, own: false };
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
  { name: 'On This Day', stamp: "'21 12 11", label: 'On This Day, 5 years' },
  { name: 'November', stamp: "'26 11", label: 'November 2026 recap' },
  { name: 'Autumn', stamp: "'26 09-11", label: 'Autumn 2026 recap' },
  { name: '2025', stamp: "'25", label: '2025 recap' },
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
  stamp: string;
  text: string;
  seen: boolean;
  photo: string;
}

export function recentDays({ seen, photos }: State): RecentDay[] {
  return [10, 9, 8, 7, 6, 5].map((day, at) => ({
    key: String(day),
    stamp: `12 ${String(day).padStart(2, '0')}`,
    text: at === 0 ? 'Yesterday' : `${String(day)} Dec`,
    seen: seen === 'seen' || (seen === 'mixed' && at >= 2),
    photo: photos[(at + 4) % photos.length] ?? '',
  }));
}

const segmentsOf: Record<string, string> = {
  '0': 'abcdef',
  '1': 'bc',
  '2': 'abged',
  '3': 'abgcd',
  '4': 'fgbc',
  '5': 'afgcd',
  '6': 'afgedc',
  '7': 'abc',
  '8': 'abcdefg',
  '9': 'abcdfg',
  '-': 'g',
};

export const digit = { width: 12, height: 20, thickness: 2.4, gap: 0.5, space: 5, tick: 5 };

type Rect = [x: number, y: number, w: number, h: number];

function segmentRects(): Record<string, Rect> {
  const { width: w, height: h, thickness: t, gap: g } = digit;
  const across = w - 2 * t - 2 * g;
  const half = h / 2 - t / 2 - 2 * g;
  return {
    a: [t + g, 0, across, t],
    g: [t + g, h / 2 - t / 2, across, t],
    d: [t + g, h - t, across, t],
    f: [0, t / 2 + g, t, half],
    b: [w - t, t / 2 + g, t, half],
    e: [0, h / 2 + g, t, half],
    c: [w - t, h / 2 + g, t, half],
  };
}

export interface Segment {
  key: string;
  rect: Rect;
  lit: boolean;
}

export interface Glyph {
  key: string;
  x: number;
  segments: Segment[];
}

export function layout(text: string): { glyphs: Glyph[]; width: number } {
  const rects = segmentRects();
  let x = 0;
  const glyphs = Array.from(text).map((char, at) => {
    const at_x = x;
    if (char === "'") {
      x += digit.tick;
      return {
        key: String(at),
        x: at_x,
        segments: [{ key: 'tick', rect: [1, 0, digit.thickness, 6] as Rect, lit: true }],
      };
    }
    if (char === ' ') {
      x += digit.space;
      return { key: String(at), x: at_x, segments: [] };
    }
    x += digit.width + 3;
    const lit = segmentsOf[char] ?? '';
    return {
      key: String(at),
      x: at_x,
      segments: Object.entries(rects).map(([name, rect]) => ({
        key: name,
        rect,
        lit: lit.includes(name),
      })),
    };
  });
  return { glyphs, width: x };
}
