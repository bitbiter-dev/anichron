import { useState } from 'react';

const secondTapMilliseconds = 500;

function createSecondTap() {
  let openedAt = 0;
  const opened = () => {
    openedAt = Date.now();
  };
  const isOver = () => Date.now() - openedAt >= secondTapMilliseconds;
  return [opened, isOver] as const;
}

export function useSecondTap() {
  const [secondTap] = useState(createSecondTap);
  return secondTap;
}
