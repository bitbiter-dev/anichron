export function coversPage(cover: HTMLElement | null) {
  const tag = document.createElement('meta');
  tag.name = 'theme-color';
  tag.setAttribute('media', 'all');
  tag.content = getComputedStyle(cover as HTMLElement).backgroundColor;
  tag.dataset.coversPage = '';
  document.head.prepend(tag);
  return () => {
    tag.remove();
  };
}
