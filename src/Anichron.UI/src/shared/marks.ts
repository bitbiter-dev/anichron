export function shownMarks<Label>(marks: readonly (readonly [boolean, Label])[]): Label[] {
  return marks.filter(([shown]) => shown).map(([, label]) => label);
}
