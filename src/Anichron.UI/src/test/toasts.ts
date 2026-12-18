import { advance } from './time';

export const shrinkMilliseconds = 120;
export const collapseMilliseconds = 250;
export const frameMilliseconds = 16;
export const leavingMilliseconds = shrinkMilliseconds + collapseMilliseconds + frameMilliseconds;

export async function toastsLeft() {
  await advance(leavingMilliseconds);
}
