import { createChanges } from '../shared/listen';
export type MediaKind = 'picture' | 'video';

export type Wanted = readonly { url: string; kind: MediaKind }[];

export interface Downloaded {
  sourceOf: (url: string | null) => string | null;
  picturesSettled: boolean;
}

export type Rank = 'opening' | 'viewer' | 'background';

export interface Claim {
  keep: (wanted: Wanted) => void;
  withdraw: () => void;
}

export interface Downloads {
  claim: (rank: Rank) => Claim;
  picture: (url: string) => Promise<boolean>;
  sourceOf: (url: string | null) => string | null;
  failed: (url: string | null) => boolean;
  retry: (url: string | null) => void;
  snapshot: () => Downloaded;
  subscribe: (listener: () => void) => () => void;
}

export interface ObjectUrls {
  create(blob: Blob, url: string): string;
  free(source: string): void;
  isObjectUrl(source: string): boolean;
}

export type Renewal = (source: string) => Promise<boolean>;

export interface Media {
  loadImage(url: string): Promise<boolean>;
  downloads: Downloads;
  renewOnce: () => Renewal;
  unwatchLeaving: () => void;
}

function browserObjectUrls(): ObjectUrls {
  return {
    create: (blob) => URL.createObjectURL(blob),
    free: (source) => {
      URL.revokeObjectURL(source);
    },
    isObjectUrl: (source) => source.startsWith('blob:'),
  };
}

function renewingOnce(renew: () => Promise<void>, objectUrls: ObjectUrls) {
  return (): Renewal => {
    let renewed = false;
    return async (source) => {
      if (renewed || objectUrls.isObjectUrl(source)) return false;
      renewed = true;
      await renew();
      return true;
    };
  };
}

interface Download {
  url: string;
  kind: MediaKind;
  source: string | null;
  failed: boolean;
  controller?: AbortController;
  settled: Promise<boolean>;
  settle: (done: boolean) => void;
}

function newDownload(url: string, kind: MediaKind): Download {
  let settle: (done: boolean) => void = () => undefined;
  const settled = new Promise<boolean>((resolve) => {
    settle = resolve;
  });
  return { url, kind, source: null, failed: false, settled, settle };
}

interface Leaving {
  whenStaying: (run: () => void) => void;
  unwatch: () => void;
}

function watchLeaving(page: EventTarget): Leaving {
  const leavingEvents = ['beforeunload', 'pagehide', 'unload'];
  let leaving = false;
  let held: (() => void)[] = [];
  const stay = () => {
    leaving = false;
    const run = held;
    held = [];
    for (const later of run) later();
  };
  const leave = () => {
    leaving = true;
    setTimeout(stay, 0);
  };
  for (const type of leavingEvents) page.addEventListener(type, leave, { capture: true });
  return {
    whenStaying(run) {
      if (leaving) held.push(run);
      else run();
    },
    unwatch() {
      for (const type of leavingEvents) page.removeEventListener(type, leave, { capture: true });
    },
  };
}

async function decodeSource(source: string) {
  const image = new Image();
  image.src = source;
  await image.decode();
}

interface Holding {
  rank: Rank;
  wants: Wanted;
  until?: string;
}

function createDownloads(
  renewOnce: () => Renewal,
  objectUrls: ObjectUrls,
  leaving: Leaving,
): Downloads {
  const cacheLimits: Record<MediaKind, number> = { picture: 60, video: 10 };
  const ranks: readonly Rank[] = ['opening', 'viewer', 'background'];
  const wanted = new Map<string | null, Download>();
  const cached = new Map<string, Download>();
  let holding: readonly Holding[] = [];
  let order: Wanted = [];
  let active: Download | undefined;
  const changes = createChanges();
  const sourceOf = (url: string | null) => wanted.get(url)?.source ?? null;
  const settled = ({ source, failed }: Download) => source !== null || failed;

  function downloaded(): Downloaded {
    const sources = new Map([...wanted].map(([url, { source }]) => [url, source]));
    return {
      sourceOf: (url) => sources.get(url) ?? null,
      picturesSettled: order.every(
        ({ url, kind }) => kind === 'video' || settled(wanted.get(url) as Download),
      ),
    };
  }

  let snapshot = downloaded();

  function changed() {
    snapshot = downloaded();
    changes.notify();
  }

  async function body(url: string, signal: AbortSignal) {
    const request = () => fetch(new URL(url, location.origin), { signal });
    let response = await request();
    if (response.status === 401 && (await renewOnce()(url))) response = await request();
    if (!response.ok || !response.body) return null;
    const chunks: BlobPart[] = [];
    const reader = response.body.getReader();
    for (let read = await reader.read(); !read.done; read = await reader.read()) {
      chunks.push(read.value);
      changes.notify();
    }
    return new Blob(chunks, { type: response.headers.get('Content-Type') ?? '' });
  }

  async function load(download: Download, signal: AbortSignal) {
    const blob = await body(download.url, signal);
    if (!blob) return null;
    await new Promise<void>((resolve) => {
      leaving.whenStaying(resolve);
    });
    const source = objectUrls.create(blob, download.url);
    if (download.kind === 'picture')
      await decodeSource(source).catch((error: unknown) => {
        objectUrls.free(source);
        throw error;
      });
    return source;
  }

  function finish(download: Download, controller: AbortController, source: string | null) {
    if (download.controller !== controller) {
      if (source) objectUrls.free(source);
      return;
    }
    active = undefined;
    download.source = source;
    download.failed = !source;
    download.settle(Boolean(source));
    release(({ until }) => until === download.url);
    update(true);
  }

  function startNext() {
    const next = order
      .map(({ url }) => wanted.get(url) as Download)
      .find((download) => !settled(download));
    if (next === active) return;
    if (active) {
      (active.controller as AbortController).abort();
      active.controller = undefined;
    }
    active = next;
    if (!next) return;
    const controller = new AbortController();
    next.controller = controller;
    const publish = (source: string | null) => {
      leaving.whenStaying(() => {
        finish(next, controller, source);
      });
    };
    load(next, controller.signal).then(publish, () => {
      publish(null);
    });
  }

  function evict() {
    for (const [kind, limit] of Object.entries(cacheLimits)) {
      const old = [...cached.values()].filter((download) => download.kind === kind);
      for (const { url, source } of old.slice(0, Math.max(0, old.length - limit))) {
        cached.delete(url);
        objectUrls.free(source as string);
      }
    }
  }

  function drop(download: Download) {
    wanted.delete(download.url);
    if (download.source) {
      cached.set(download.url, download);
      evict();
      return;
    }
    download.settle(false);
  }

  function release(ends: (held: Holding) => boolean) {
    holding = holding.filter((held) => !ends(held));
  }

  function update(sourcesChanged = false) {
    const kinds = new Map(
      holding.flatMap(({ wants }) => wants.map(({ url, kind }) => [url, kind] as const)),
    );
    const dropped = [...wanted.values()].filter(({ url }) => !kinds.has(url));
    const added = [...kinds].filter(([url]) => !wanted.has(url));
    for (const download of dropped) drop(download);
    for (const [url, kind] of added) {
      wanted.set(url, cached.get(url) ?? newDownload(url, kind));
      cached.delete(url);
    }
    const top = ranks.find((rank) => holding.some((held) => held.rank === rank));
    order = holding.filter(({ rank }) => rank === top).flatMap(({ wants }) => wants);
    const moved = sourcesChanged || dropped.length + added.length > 0;
    if (moved || downloaded().picturesSettled !== snapshot.picturesSettled) changed();
    startNext();
  }

  function claim(rank: Rank, until?: string): Claim {
    let entry: Holding | undefined;
    return {
      keep(wants) {
        if (rank === 'viewer') release((held) => held.rank === 'opening');
        if (entry && holding.includes(entry)) entry.wants = wants;
        else {
          entry = { rank, wants, until };
          holding = [...holding, entry];
        }
        update();
      },
      withdraw() {
        release((held) => held === entry);
        update();
      },
    };
  }

  return {
    claim,
    picture(url) {
      const known = wanted.get(url) ?? cached.get(url);
      if (known && settled(known)) return known.settled;
      claim('opening', url).keep([{ url, kind: 'picture' }]);
      return (wanted.get(url) as Download).settled;
    },
    sourceOf,
    failed: (url) => wanted.get(url)?.failed === true,
    retry(url) {
      const download = wanted.get(url);
      if (!download?.failed) return;
      wanted.set(download.url, newDownload(download.url, download.kind));
      changed();
      startNext();
    },
    snapshot: () => snapshot,
    subscribe: changes.subscribe,
  };
}

async function decodeImage(url: string) {
  const image = new Image();
  image.src = url;
  await image.decode();
  return true;
}

export function createMedia(
  renew: () => Promise<void>,
  objectUrls: ObjectUrls = browserObjectUrls(),
): Media {
  const renewOnce = renewingOnce(renew, objectUrls);
  const leaving = watchLeaving(window);
  return {
    loadImage: (url) => decodeImage(url).catch(() => false),
    downloads: createDownloads(renewOnce, objectUrls, leaving),
    renewOnce,
    unwatchLeaving: leaving.unwatch,
  };
}
