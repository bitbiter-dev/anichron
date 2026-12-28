import { cpSync, mkdirSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const media = fileURLToPath(new URL('media', import.meta.url));
const copyAt = (folder: string) => join(media, 'run', folder);

export function copyMediaLibrary(folder: string, files = ['.']) {
  const copy = copyAt(folder);
  rmSync(copy, { recursive: true, force: true });
  mkdirSync(copy);
  for (const file of files)
    cpSync(join(media, 'mira', file), join(copy, file), { recursive: true });
}

export function deleteFromCopy(folder: string, file: string) {
  rmSync(join(copyAt(folder), file));
}
