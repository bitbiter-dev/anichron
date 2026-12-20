import { TestRunner, type RunnerTask, type RunnerTestSuite } from 'vitest';

declare module 'vitest' {
  export interface ProvidedContext {
    disableBail?: boolean;
  }
}

export default class BailRunner extends TestRunner {
  #failed = false;

  override async onBeforeRunSuite(suite: RunnerTestSuite) {
    if (this.#bails()) suite.mode = 'skip';
    await super.onBeforeRunSuite(suite);
  }

  override async onBeforeRunTask(test: RunnerTask) {
    if (this.#bails()) test.mode = 'skip';
    await super.onBeforeRunTask(test);
  }

  override onAfterRunTask(test: RunnerTask) {
    if (test.result?.state === 'fail') this.#failed = true;
    super.onAfterRunTask(test);
  }

  #bails() {
    return this.#failed && this.injectValue('disableBail') !== true;
  }
}
