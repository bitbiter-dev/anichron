export function pressWhileOpen(isOpen: boolean, onPress: () => void) {
  return isOpen ? onPress : undefined;
}
