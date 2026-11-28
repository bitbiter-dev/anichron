import { startApp, type AppContext } from '../app/start-app';

let running: (() => void)[] = [];

export function startTestApp(context: AppContext) {
  const stop = startApp(context);
  running.push(stop);
  return () => {
    running = running.filter((other) => other !== stop);
    stop();
  };
}

export function stopApps() {
  for (const stop of running) stop();
  running = [];
}
