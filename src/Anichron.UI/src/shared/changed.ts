import { useState } from 'react';

export function useChangedSinceMount(value: unknown) {
  const [first] = useState(value);
  const [changed, setChanged] = useState(false);
  if (value !== first && !changed) setChanged(true);
  return changed;
}
