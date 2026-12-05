import type { ParseKeys } from 'i18next';
import { useState } from 'react';

type Outcome = 'copied' | 'failed';

function outcomeLabel(outcome: Outcome | undefined): ParseKeys {
  return outcome ? `clipboard.${outcome}` : 'clipboard.copy';
}

function writer(): Clipboard | undefined {
  return navigator.clipboard;
}

export function useCopy(text: string) {
  const [outcome, setOutcome] = useState<Outcome>();
  const clipboard = writer();
  return {
    label: outcomeLabel(outcome),
    announcement: outcome && outcomeLabel(outcome),
    copy:
      clipboard &&
      (() => {
        void clipboard.writeText(text).then(
          () => {
            setOutcome('copied');
          },
          () => {
            setOutcome('failed');
          },
        );
      }),
  };
}
