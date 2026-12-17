import { render, screen } from '@testing-library/react';
import type { ReactNode } from 'react';
import { Button, type ButtonRenderProps } from 'react-aria-components';
import { describe, expect, it } from 'vitest';
import { drive } from '../../test/pins';
import { type Part, type PinTarget, PinnedContext, pins, usePinned } from './pinned';

const flags = ['isHovered', 'isPressed', 'isFocused', 'isFocusVisible'] as const;

function shown(state: object) {
  const reported = state as Partial<Record<(typeof flags)[number], boolean>>;
  return flags.filter((flag) => reported[flag]).join(' ') || 'none';
}

function Probe({ part, id }: { part: Part; id?: string }) {
  const pin = usePinned(part, id);
  return <span data-testid={`${part}:${id ?? ''}`}>{shown(pin({ isDisabled: false }))}</span>;
}

function pinnedTo(pinned: PinTarget | null, children: ReactNode) {
  return render(<PinnedContext value={pinned}>{children}</PinnedContext>);
}

describe('a pin', () => {
  it.each(['focus', 'hover', 'press'] as const)(
    'is the state a button reports under its input (%s)',
    async (pin) => {
      let reported: ButtonRenderProps | undefined;
      render(
        <Button>
          {(state) => {
            reported = state;
            return 'Sign in';
          }}
        </Button>,
      );

      await drive(pin, screen.getByRole('button', { name: 'Sign in' }));

      expect(shown(reported ?? {})).toBe(shown(pins()[pin]));
    },
  );
});

describe('usePinned', () => {
  it('leaves the state alone without a pin', () => {
    pinnedTo(null, <Probe part="button" />);

    expect(screen.getByTestId('button:')).toHaveTextContent('none');
  });

  it('adds the pin to the part it names', () => {
    pinnedTo({ part: 'button', pin: 'press' }, <Probe part="button" />);

    expect(screen.getByTestId('button:')).toHaveTextContent('isHovered isPressed isFocused');
  });

  it('keeps what the component reports beside the pin', () => {
    function Keeps() {
      return (
        <span data-testid="kept">{JSON.stringify(usePinned('button')({ isDisabled: true }))}</span>
      );
    }
    pinnedTo({ part: 'button', pin: 'hover' }, <Keeps />);

    expect(screen.getByTestId('kept')).toHaveTextContent('{"isDisabled":true,"isHovered":true}');
  });

  it('leaves another part alone', () => {
    pinnedTo(
      { part: 'toast', pin: 'focus' },
      <>
        <Probe part="toast" />
        <Probe part="button" />
      </>,
    );

    expect(screen.getByTestId('toast:')).toHaveTextContent('isFocused isFocusVisible');
    expect(screen.getByTestId('button:')).toHaveTextContent('none');
  });

  it('pins only the item its id names', () => {
    pinnedTo(
      { part: 'option', id: 'bursts', pin: 'focus' },
      <>
        <Probe part="option" id="crawl" />
        <Probe part="option" id="bursts" />
        <Probe part="option" />
      </>,
    );

    expect(screen.getByTestId('option:crawl')).toHaveTextContent('none');
    expect(screen.getByTestId('option:bursts')).toHaveTextContent('isFocused isFocusVisible');
    expect(screen.getByTestId('option:')).toHaveTextContent('none');
  });

  it('pins no item when the pin names none', () => {
    pinnedTo({ part: 'option', pin: 'hover' }, <Probe part="option" id="crawl" />);

    expect(screen.getByTestId('option:crawl')).toHaveTextContent('none');
  });
});
