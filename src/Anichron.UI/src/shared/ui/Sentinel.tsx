import type { RefCallback } from 'react';

export function Sentinel({ attach }: { attach: RefCallback<Element> }) {
  return <div ref={attach} aria-hidden />;
}
