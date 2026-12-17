import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { paintsBlurhashes } from '../test/canvas';
import { drive } from '../test/pins';
import { DesignFrame } from './DesignApp';
import { type PinnedEntry, pinnedEntries } from './pinned-entries';
import { Pinned } from './Pinned';

const pressSelection = /(^|;)\s*(-webkit-)?user-select:\s*none;?/g;

function drawn(element: Element, depth = 0): string[] {
  const line = [
    '  '.repeat(depth) + element.tagName.toLowerCase(),
    element.getAttribute('class') ?? '',
    (element.getAttribute('style') ?? '').replace(pressSelection, '$1').trim(),
  ].join(' | ');
  return [line, ...[...element.children].flatMap((child) => drawn(child, depth + 1))];
}

async function shown(entry: PinnedEntry, page: () => React.ReactNode) {
  const { container, unmount } = render(<DesignFrame page={page} />);
  const part = await screen.findByRole(entry.part.role, { name: entry.part.name });
  return { container, part, unmount };
}

describe.each(pinnedEntries().map((entry) => [`${entry.section}: ${entry.name}`, entry] as const))(
  '%s',
  (_, entry) => {
    it('draws what the component draws under the real input', async () => {
      paintsBlurhashes();
      const pinned = await shown(entry, () => <Pinned {...entry.pinned}>{entry.render()}</Pinned>);
      const expected = drawn(pinned.container);
      pinned.unmount();

      const bare = await shown(entry, entry.render);
      const before = drawn(bare.container);
      await drive(entry.pinned.pin, bare.part, entry.keys);

      expect(drawn(bare.container)).toEqual(expected);
      expect(before).not.toEqual(expected);
    });
  },
);
