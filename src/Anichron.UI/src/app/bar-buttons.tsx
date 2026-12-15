import { glassButton, roundButton } from '../shared/ui/CloseButton';
import { tv } from '../shared/ui/tv';

export const returnButton = tv({
  base: `${roundButton} ${glassButton} size-(--pill-height) starting:scale-75 starting:opacity-0`,
});
