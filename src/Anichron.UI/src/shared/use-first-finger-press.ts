import { useState } from 'react';
import { usePress } from 'react-aria/usePress';
import { createFirstFinger } from './first-finger';

export function useFirstFingerPress() {
  const [finger] = useState(createFirstFinger);
  const { pressProps, isPressed } = usePress({});
  return { isPressed, pressProps: { ...pressProps, ref: finger.attach } };
}
