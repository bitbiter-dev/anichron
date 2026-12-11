import { paintsBlurhashes } from '../test/canvas';
import { render, screen } from '@testing-library/react';
import { expect, it } from 'vitest';
import tokens from '../shared/ui/tokens.css?raw';
import { DesignApp } from './DesignApp';

it('renders every section of the design page', async () => {
  paintsBlurhashes();
  render(<DesignApp tokens={tokens} />);

  expect(await screen.findByRole('heading', { level: 1, name: 'Anichron design' })).toBeVisible();
  for (const section of ['Palette', 'Glass', 'Floating glass', 'Components'])
    expect(screen.getByRole('heading', { level: 2, name: section })).toBeVisible();
});
