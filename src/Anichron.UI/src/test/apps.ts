import { startApp, type AppContext } from '../app/start-app';

let running: (() => void)[] = [];

export function startTestApp(context: AppContext, ...teardowns: (() => void)[]) {
  const stopApp = startApp(context);
  const stop = () => {
    stopApp();
    for (const teardown of teardowns) teardown();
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
