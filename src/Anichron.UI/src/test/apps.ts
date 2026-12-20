import { startApp, type AppContext } from '../app/start-app';

let running: (() => void)[] = [];

export function startTestApp(context: AppContext, teardown: () => void = () => undefined) {
  const stopApp = startApp(context);
  const stop = () => {
    stopApp();
    teardown();
  };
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
