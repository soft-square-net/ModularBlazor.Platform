// Sample sources and ad plan, shared by the full-page video demo (video.html) and Components ▸ Plugins ▸ Video.
// Public test streams (their owners' terms apply): the Shaka Player demo's HLS, Akamai's DASH Big Buck Bunny (c)
// Blender Foundation, CC BY 3.0. The ad video is MDN's CC0 sample.

export const SOURCES = {
  hls: 'https://storage.googleapis.com/shaka-demo-assets/bbb-dark-truths-hls/hls.m3u8',
  dash: 'https://dash.akamaized.net/akamai/bbb_30fps/bbb_30fps.mpd',
  mp4: 'https://test-videos.co.uk/vids/bigbuckbunny/mp4/h264/720/Big_Buck_Bunny_720_10s_1MB.mp4',
};
export const AD_VIDEO = 'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4';
export const adImage = (name) => new URL(`./ads/${name}`, import.meta.url).href;

/** A pre-roll pod, an overlay at 0:25, a video ad at 0:45, an HTML card halfway and a post-roll. */
export function samplePlan() {
  return {
    type: 'mudtail-ad-plan', version: 1,
    policy: { minGap: 15, skipAfter: 5, maxNonSkippable: 30, maxPodLength: 90, seek: 'last' }, // minGap is 120 s on real sites
    breaks: [
      { id: 'pre', offset: 'start', ads: [
        { id: 'img1', type: 'image', src: adImage('sponsor-wide.svg'), alt: 'Demo Sponsor: learn more', duration: 5, skipAfter: 3, clickUrl: 'https://example.com/?from=pre', advertiser: 'Demo Sponsor' },
        { id: 'img2', type: 'image', src: adImage('sponsor-two.svg'), alt: 'Second ad in the pod', duration: 6, skipAfter: null },
      ] },
      { id: 'ovl', kind: 'overlay', offset: 25, duration: 12, place: 'bottom', size: 'banner', ads: [
        { id: 'ban', type: 'image', src: adImage('banner.svg'), alt: 'Overlay banner ad', duration: 12, clickUrl: 'https://example.com/?from=overlay' },
      ] },
      { id: 'mid1', offset: '00:45', ads: [
        { id: 'vid1', type: 'video', sources: [{ src: AD_VIDEO, type: 'video/mp4' }], clickUrl: 'https://example.com/?from=mid', advertiser: 'Flowers Inc.' },
      ] },
      { id: 'mid2', offset: '50%', ads: [
        { id: 'card', type: 'html', duration: 6, html: '<body style="margin:0;display:grid;place-items:center;height:100vh;font:600 28px system-ui;background:#fef3c7;color:#78350f">A sandboxed HTML sponsor card</body>' },
      ] },
      { id: 'post', offset: 'end', ads: [
        { id: 'img3', type: 'image', src: adImage('sponsor-wide.svg'), alt: 'Demo Sponsor', duration: 5 },
      ] },
    ],
  };
}

/** Google's public IMA sample tags (test ads, no revenue): https://developers.google.com/interactive-media-ads/docs/sdks/html5/client-side/tags */
const googleTag = (unit, more = '') => `https://pubads.g.doubleclick.net/gampad/ads?iu=/21775744923/external/${unit}&sz=640x480&gdfp_req=1&output=vast&unviewed_position_start=1&env=vp&impl=s&correlator=[CACHEBUSTING]${more}`;

/** A skippable Google pre-roll, and a break at 0:20 whose tag has no ad, so our own ad stands in. */
export function googlePlan() {
  const house = (id) => ({ id, type: 'image', fallbackOnly: true, src: adImage('sponsor-wide.svg'), alt: 'Our own ad, shown because Google had none', duration: 5 });
  return {
    type: 'mudtail-ad-plan', version: 1, policy: { minGap: 0 },
    breaks: [
      { id: 'pre', offset: 'start', ads: [{ id: 'google', type: 'ima', tagUrl: googleTag('single_preroll_skippable') }, house('house1')] },
      { id: 'nofill', offset: 20, ads: [{ id: 'empty', type: 'ima', tagUrl: googleTag('mudtail_demo_no_such_unit') }, house('house2')] },
    ],
  };
}
