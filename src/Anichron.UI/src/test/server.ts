import { setupServer } from 'msw/node';
import { refreshFails } from './handlers/auth';
import { noRecentDays, nothingOnThisDay, seenAnswers } from './handlers/flashbacks';
import { emptyLibrary, visitAnswers } from './handlers/library';
import { proxyAnswers } from './handlers/proxies';

export const server = setupServer(
  refreshFails(),
  nothingOnThisDay(),
  noRecentDays(),
  seenAnswers(),
  proxyAnswers(),
  emptyLibrary(),
  visitAnswers(),
);
