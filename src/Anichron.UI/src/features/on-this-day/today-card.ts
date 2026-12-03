import type { Claim, Downloads } from '../../api/media';

export function keptArrivals(
  downloads: Pick<Downloads, 'subscribe'>,
  claim: Claim,
  others: readonly string[],
  keeps: boolean,
) {
  return (listener: () => void) => {
    const stop = downloads.subscribe(listener);
    if (keeps) claim.keep(others.map((url) => ({ url, kind: 'picture' })));
    return () => {
      stop();
      claim.withdraw();
    };
  };
}
