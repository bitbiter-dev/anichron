import { useState } from 'react';

export function useChangedSinceMount(value: unknown) {
  const [first] = useState(value);
  return value !== first;
}
