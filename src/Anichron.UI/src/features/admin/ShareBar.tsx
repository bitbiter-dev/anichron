import { tv } from '../../shared/ui/tv';
import { widthOf } from './share';

const partStyles = tv({
  base: 'block h-full rounded-full',
  variants: { resting: { true: 'bg-fg-muted', false: 'bg-accent' } },
});

export function ShareBar({ share, resting = false }: { share: number; resting?: boolean }) {
  return (
    <span aria-hidden className="block h-2 w-full overflow-hidden rounded-full bg-fg/10">
      <span className={partStyles({ resting })} style={{ width: widthOf(share) }} />
    </span>
  );
}
