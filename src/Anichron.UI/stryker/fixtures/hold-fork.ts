import { createVitest } from 'vitest/node';
import { keptForks } from '../kept-forks.ts';

const root = import.meta.dirname;
const vitest = await createVitest({
  root,
  config: `${root}/vitest.config.ts`,
  pool: keptForks(),
  watch: false,
  maxWorkers: 1,
});
const [project] = vitest.projects;
if (project)
  await vitest.runTestSpecifications([project.createSpecification(`${root}/pid.fixture.ts`)]);
const pids = vitest.state
  .getFiles()
  .flatMap((file) => file.tasks)
  .map((task) => (task.meta as { pid?: number }).pid);
console.log(String(pids[0]));
setInterval(() => undefined, 1000);
