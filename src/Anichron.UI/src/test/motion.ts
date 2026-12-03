let waiting: { callback: FrameRequestCallback; id: number } | undefined;

function onCurrentClock(callback: FrameRequestCallback) {
  const id = globalThis.requestAnimationFrame((time) => {
    waiting = undefined;
    callback(time);
  });
  waiting = { callback, id };
  return id;
}

const { requestAnimationFrame } = globalThis;
globalThis.requestAnimationFrame = onCurrentClock;
await import('motion/react');
globalThis.requestAnimationFrame = requestAnimationFrame;

export function settleMotionFrames() {
  for (let frame = 0; waiting; frame++) {
    if (frame === 100)
      throw new Error('Motion still asks for frames after 100, with the test cleaned up.');
    const { callback, id } = waiting;
    waiting = undefined;
    cancelAnimationFrame(id);
    callback(performance.now());
  }
}
