import { glassButton, roundButton } from '../shared/ui/CloseButton';

export function barIcon() {
  return 'size-6.25';
}

export function returnButton() {
  return `${roundButton} ${glassButton} size-(--pill-height) starting:scale-75 starting:opacity-0`;
}
