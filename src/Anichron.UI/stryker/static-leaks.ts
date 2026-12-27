import { relative } from 'node:path';

interface PlannedMutant {
  fileName: string;
  location: { start: { line: number } };
  static?: boolean;
  coveredBy?: readonly string[];
}

interface PlanReady {
  mutantPlans: readonly { mutant: PlannedMutant }[];
}

export function staticLeaks({ mutantPlans }: PlanReady, root: string) {
  const testsByPlace = new Map<string, Set<string>>();
  for (const { mutant } of mutantPlans) {
    if (mutant.static !== true) continue;
    const place = `${relative(root, mutant.fileName)}:${String(mutant.location.start.line + 1)}`;
    for (const test of mutant.coveredBy ?? [])
      testsByPlace.set(place, (testsByPlace.get(place) ?? new Set()).add(test));
  }
  return [...testsByPlace]
    .sort(([a], [b]) => a.localeCompare(b, 'en', { numeric: true }))
    .flatMap(([place, tests]) => [
      `${place}, covered by`,
      ...[...tests].sort().map((test) => `  ${test}`),
    ]);
}

class StaticLeaksReporter {
  static inject = [] as const;

  onMutationTestingPlanReady(event: PlanReady) {
    const leaks = staticLeaks(event, process.cwd());
    if (leaks.length === 0) return;
    console.error(
      [
        'these mutants are static, so each would rerun the whole suite, yet tests cover them:',
        ...leaks.map((leak) => `  ${leak}`),
      ].join('\n'),
    );
    process.exit(1);
  }
}

export const strykerPlugins = [
  { kind: 'Reporter', name: 'static-leaks', injectableClass: StaticLeaksReporter },
];
