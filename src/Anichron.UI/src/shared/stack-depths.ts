// The covers a library stack shows, front to back; `StackFace` places each depth.
export function stackDepths() {
  return [0, 1, 2] as const;
}

export type StackDepth = ReturnType<typeof stackDepths>[number];
