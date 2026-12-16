export function knobAt(count: number, place: number) {
  return {
    width: `${String(100 / count)}%`,
    transform: `translateX(${String(place * 100)}%)`,
  };
}

export function knobPlace(current: readonly ('page' | undefined)[]) {
  const index = current.indexOf('page');
  if (index < 0) return undefined;
  return knobAt(current.length, index);
}

export function knobOn<T>(options: readonly T[], chosen: T) {
  return knobPlace(options.map((option) => (option === chosen ? 'page' : undefined)));
}
