import browserslist from 'browserslist';

export function floorChromeMajor() {
  const majors = browserslist(undefined, { path: import.meta.dirname })
    .filter((entry) => entry.startsWith('chrome '))
    .map((entry) => Number(entry.slice('chrome '.length)));
  if (majors.length === 0 || !majors.every(Number.isInteger))
    throw new Error(
      `The browserslist query resolves to no plain chrome version: ${majors.join(', ')}`,
    );
  return Math.min(...majors);
}

if (import.meta.main) console.log(floorChromeMajor());
