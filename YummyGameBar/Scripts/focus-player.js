(() => {
  // Crop the document around the largest visible video or iframe. Never recreate
  // the element: doing so would restart playback or break a cross-origin player.
  const key = '__yummyGameBarFocus_v1';
  const previous = window[key];
  if (previous) {
    previous.style.remove();
    for (const [element, css] of previous.saved) {
      if (css === null) element.removeAttribute('style');
      else element.setAttribute('style', css);
    }
    previous.target.removeAttribute('data-yummy-gamebar-player');
    delete window[key];
    return 'restored';
  }
  const ranked = [...document.querySelectorAll('video, iframe')]
    .map(element => ({ element, rect: element.getBoundingClientRect(), css: getComputedStyle(element) }))
    .filter(item => item.rect.width >= 160 && item.rect.height >= 90 &&
      item.css.display !== 'none' && item.css.visibility !== 'hidden' && Number(item.css.opacity) !== 0 &&
      item.rect.bottom > 0 && item.rect.right > 0 &&
      item.rect.top < innerHeight && item.rect.left < innerWidth)
    .sort((a, b) => b.rect.width * b.rect.height - a.rect.width * a.rect.height);
  if (!ranked.length || !document.body) return 'missing';
  const target = ranked[0].element;
  const saved = [];
  for (let parent = target.parentElement; parent; parent = parent.parentElement) {
    saved.push([parent, parent.getAttribute('style')]);
    parent.style.setProperty('transform', 'none', 'important');
    parent.style.setProperty('filter', 'none', 'important');
    parent.style.setProperty('perspective', 'none', 'important');
    parent.style.setProperty('contain', 'none', 'important');
    parent.style.setProperty('content-visibility', 'visible', 'important');
    parent.style.setProperty('overflow', 'visible', 'important');
  }
  const style = document.createElement('style');
  style.textContent = `
    html, body { background: #000 !important; overflow: hidden !important; }
    body * { visibility: hidden !important; }
    [data-yummy-gamebar-player], [data-yummy-gamebar-player] * { visibility: visible !important; }
    [data-yummy-gamebar-player] {
      position: fixed !important; inset: 0 !important; width: 100vw !important;
      height: 100vh !important; min-width: 0 !important; min-height: 0 !important;
      max-width: none !important; max-height: none !important;
      margin: 0 !important; padding: 0 !important; border: 0 !important;
      transform: none !important; z-index: 2147483647 !important;
      object-fit: contain !important; background: #000 !important;
    }`;
  target.setAttribute('data-yummy-gamebar-player', '');
  (document.head || document.documentElement).appendChild(style);
  window[key] = { target, saved, style };
  return 'focused';
})();
