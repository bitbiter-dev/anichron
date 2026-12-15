import browserslist from 'browserslist';

export function oldestVersions() {
  const oldest = new Map<string, string>();
  for (const entry of browserslist(undefined, { path: import.meta.dirname })) {
    const [browser = '', version = ''] = entry.split(' ');
    oldest.set(browser, version);
  }
  return oldest;
}

export function floorChromeMajor() {
  const version = oldestVersions().get('chrome');
  const major = Number(version);
  if (!Number.isInteger(major))
    throw new Error(
      `The browserslist query resolves to no plain chrome version: ${version ?? 'none'}`,
    );
  return major;
}

if (import.meta.main) {
  if (process.argv[2] === 'chrome') console.log(floorChromeMajor());
  else for (const [browser, version] of oldestVersions()) console.log(`${browser} ${version}`);
}
