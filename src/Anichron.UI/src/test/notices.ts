const loopAfter = 10;
let looped = false;

export function noticeGuard() {
  let depth = 0;
  return (notify: () => void) => {
    if (depth >= loopAfter) {
      looped = true;
      return;
    }
    depth += 1;
    try {
      notify();
    } finally {
      depth -= 1;
    }
  };
}

export function forgetNoticeLoop() {
  const was = looped;
  looped = false;
  return was
    ? new Error(
        `download listeners were told of changes ${String(loopAfter)} deep, each inside the last`,
      )
    : undefined;
}
