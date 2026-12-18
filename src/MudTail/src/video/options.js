// What data-mud="video" reads from its element: the data attributes, and over them the options of an inline
// <script type="application/json"> (an ad plan, captions).

export function playerOptions(el) {
  const d = el.dataset;
  const inline = el.querySelector(':scope > script[type="application/json"]')?.textContent;
  const fromData = {
    src: d.src, poster: d.poster, title: d.title, adPlanSrc: d.adPlanSrc, autoplay: d.autoplay || 'none',
    reportUrl: d.reportUrl, videoId: d.videoId, consent: { ads: d.consentAds === 'true' },
  };
  return inline ? { ...fromData, ...JSON.parse(inline) } : fromData;
}

/** Takes away the plain <video data-mud-fallback> the server wrote, once the player is in its place. */
export function removeFallback(el) {
  el.querySelector(':scope > video[data-mud-fallback]')?.remove();
}
