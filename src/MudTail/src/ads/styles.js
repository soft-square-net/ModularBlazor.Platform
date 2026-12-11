// MudTail Ads: the slot styles. Logical properties only (margin-block, inset-inline-end …), so RTL pages need nothing
// extra. System colours (Canvas, GrayText) follow the page's colour scheme without MudTail's tokens, which the site
// edition does not load; the --mud-ad-* variables override them.
//
// The reserved room (--mud-ad-reserve, set by the behaviour per device class) holds the place of the ad before it
// arrives, so the article below does not jump. Empty, blocked, closed and switched-off slots take no room at all.

export const ADS_CSS = `
.mud-ad {
  display: block;
  position: relative;
  box-sizing: border-box;
  min-block-size: calc(var(--mud-ad-reserve, 0px) + var(--mud-ad-label-size, 1.25rem));
  margin-block: var(--mud-ad-gap, 1.5rem);
  margin-inline: auto;
  max-inline-size: 100%;
  text-align: center;
  overflow: hidden;
}
.mud-ad::before {
  content: attr(data-ad-label);
  display: block;
  block-size: var(--mud-ad-label-size, 1.25rem);
  font: 500 0.6875rem/var(--mud-ad-label-size, 1.25rem) system-ui, sans-serif;
  letter-spacing: 0.04em;
  color: var(--mud-ad-label-color, GrayText);
}
.mud-ad iframe { display: block; margin-inline: auto; border: 0; }
.mud-ad[data-state="empty"], .mud-ad[data-state="failed"], .mud-ad[data-state="off"], .mud-ad[data-state="closed"] {
  display: none !important;
}
/* The room in the first paint (A2-5): Site writes --mud-ad-reserve-m (phones) and --mud-ad-reserve-d (768px and up) on a slot the
   design placed, with data-ad-reserve="m|d|md" for the device classes that have any. The behaviour then sets --mud-ad-reserve itself. */
.mud-ad[data-ad-reserve] {
  --mud-ad-reserve: var(--mud-ad-reserve-m, 0px);
  min-block-size: calc(var(--mud-ad-reserve) + var(--mud-ad-label-size, 1.25rem));
}
@media (min-width: 768px) {
  .mud-ad[data-ad-reserve] { --mud-ad-reserve: var(--mud-ad-reserve-d, 0px); }
  .mud-ad[data-ad-reserve="m"] { display: none; }
}
@media (max-width: 767.98px) { .mud-ad[data-ad-reserve="d"] { display: none; } }
/* A rail is a desktop sticky rectangle in the page's aside: it follows the reader inside its column, one per view. */
.mud-ad--rail {
  position: sticky;
  inset-block-start: var(--mud-ad-rail-top, 1rem);
  margin-block: 0;
  align-self: start;
}
.mud-ad--mobile-anchor {
  position: fixed;
  inset-inline: 0;
  inset-block-end: 0;
  z-index: var(--mud-ad-anchor-z, 1000);
  margin: 0;
  min-block-size: 0;
  max-block-size: 30vh;
  padding-block-end: env(safe-area-inset-bottom, 0px);
  background: var(--mud-ad-anchor-bg, Canvas);
  box-shadow: 0 -2px 10px rgb(0 0 0 / 0.18);
  transition: transform 0.25s ease;
}
.mud-ad--mobile-anchor::before { block-size: 1rem; line-height: 1rem; }
.mud-ad--mobile-anchor:not([data-state="rendered"]) { transform: translateY(110%); visibility: hidden; }
.mud-ad__close {
  position: absolute;
  inset-block-start: 0;
  inset-inline-end: 0.25rem;
  inline-size: 1.75rem;
  block-size: 1.75rem;
  display: grid;
  place-items: center;
  padding: 0;
  border: 0;
  border-radius: 999px;
  background: transparent;
  color: var(--mud-ad-label-color, GrayText);
  font: 1.25rem/1 system-ui, sans-serif;
  cursor: pointer;
}
.mud-ad__close:hover { color: CanvasText; }
.mud-ad__close:focus-visible { outline: 2px solid Highlight; outline-offset: 1px; }
@media (prefers-reduced-motion: reduce) { .mud-ad--mobile-anchor { transition: none; } }
`;
