import type { blurhashOf } from './blurhash';

export type BlurhashPicture = NonNullable<ReturnType<typeof blurhashOf>>;

export function layers() {
  return [
    'z-3',
    'z-2 translate-x-1 -translate-y-1 scale-95 opacity-85',
    'z-1 translate-x-2 -translate-y-2 scale-90 opacity-60',
  ] as const;
}

export function layerState<S extends object>(front: boolean, state: S): Partial<S> {
  return front ? state : {};
}
