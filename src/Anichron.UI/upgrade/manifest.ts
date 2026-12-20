// What a release's seed made, read back by a later checkout (scripts/upgrade-check.sh).
// A release's seed writes it and the next version's read-back reads it, so its
// fields are only ever added, every added field is optional, and the read-back
// skips one that is missing.
import { readFileSync, writeFileSync } from 'node:fs';

export interface UpgradeManifest {
  users: { id: string; username: string; password: string }[];
  storageConfigs: { id: string; ownerId: string; rootPath: string }[];
  interactions: {
    username: string;
    assetId: string;
    date: string;
    liked?: true;
    starred?: true;
    hidden?: true;
  }[];
}

export function requiredVariable(name: string) {
  const value = process.env[name];
  if (!value) throw new Error(`${name} must be set (scripts/upgrade-check.sh).`);
  return value;
}

const path = () => requiredVariable('UPGRADE_MANIFEST');

export function writeManifest(manifest: UpgradeManifest) {
  writeFileSync(path(), `${JSON.stringify(manifest, null, 2)}\n`);
}

export function readManifest() {
  return JSON.parse(readFileSync(path(), 'utf8')) as UpgradeManifest;
}
