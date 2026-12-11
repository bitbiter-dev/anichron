export function knobPlace(current: readonly ('page' | undefined)[]) {
  const index = current.indexOf('page');
  if (index < 0) return undefined;
  return {
    width: `${String(100 / current.length)}%`,
    transform: `translateX(${String(index * 100)}%)`,
  };
}
