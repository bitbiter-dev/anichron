export interface StackedCover {
  layer: string;
  front: boolean;
}

function layers() {
  return [
    'z-3',
    'z-2 translate-x-1 -translate-y-1 scale-95 opacity-85',
    'z-1 translate-x-2 -translate-y-2 scale-90 opacity-60',
  ];
}

export function stacked<C extends object>(covers: readonly C[]): (C & StackedCover)[] {
  return layers()
    .slice(0, covers.length)
    .map((layer, at) => ({ ...(covers[at] as C), layer, front: at === 0 }));
}

export function layerState<S extends object>(front: boolean, state: S): Partial<S> {
  return front ? state : {};
}
