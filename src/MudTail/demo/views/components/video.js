// Components ▸ Plugins ▸ Video: the video plugin. A player with self-served ads, and the editor that places ad breaks.
import { use, hasPlugin, createComponent, createMudButton } from 'mudtail';
import video from 'mudtail/video';
import { componentPage } from './page.js';
import { SOURCES, AD_VIDEO, adImage, samplePlan, googlePlan } from '../../video/sample.js';

const ensure = () => { if (!hasPlugin('video')) use(video); };

const log = () => {
  const p = document.createElement('p');
  p.className = 'cp-tree-log';
  p.setAttribute('role', 'status');
  return p;
};

const row = () => { const r = document.createElement('div'); r.className = 'cp-row'; return r; };

/** A player with the sample plan and a status line that shows the last ad event. */
function mountPlayer(options, extra = null) {
  return (el) => {
    ensure();
    const host = document.createElement('div');
    host.style.maxWidth = '960px';
    const status = log();
    status.textContent = 'Press play: the pre-roll starts first.';
    const handle = createComponent('video-player', host, options, (name, p) => {
      if (name === 'ad') status.textContent = `ad: ${p.event}${p.breakId ? ` · break ${p.breakId}` : ''}${p.adId ? ` · ad ${p.adId}` : ''}${p.count && p.index != null ? ` · ${p.index + 1} of ${p.count}` : ''}`;
      else if (name === 'ready') status.textContent = `ready: ${Number.isFinite(p.duration) ? `${Math.round(p.duration)} s` : 'live'}`;
      else if (name === 'error') status.textContent = `error: ${p.message ?? (p.errors ?? []).join('; ')}`;
      else if (name === 'ended') status.textContent = 'ended';
    });
    el.append(host);
    if (extra) el.append(extra(handle, status));
    el.append(status);
    return () => handle.dispose();
  };
}

export const VIDEO_PAGE = {
  id: 'video', label: 'Video & ads', icon: 'fileVideo',
  render: () => componentPage({
    title: 'Video player with ads', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Behaviour', 'Blazor'],
    lead: 'A plugin with two components. <strong>video-player</strong> plays MP4, HLS and DASH (hls.js and dash.js load only for those sources) with MudTail controls, captions, keyboard and RTL, and plays the ads of an <em>ad plan</em>: pre-roll, mid-roll and post-roll pods, and overlays, with image, GIF, video and HTML creatives. <strong>video-ad-editor</strong> places the breaks on a video\'s timeline and saves the plan. The editor also has a <a href="./video.html?tab=editor" target="_blank" rel="noopener"><strong>full-screen page</strong></a>.',
    examples: [
      {
        title: 'Player with an ad plan (HLS)',
        description: 'A pre-roll pod (the first ad skippable after 3 s, the second not skippable), an overlay banner at 0:25, a video ad at 0:45, an HTML card halfway and a post-roll. The yellow ticks on the progress bar are the breaks. Nothing is reported anywhere: no <code>reportUrl</code> and no consent.',
        mount: mountPlayer({ src: SOURCES.hls, title: 'Sample stream', adPlan: samplePlan() }, (handle) => {
          const r = row();
          r.appendChild(createMudButton({ text: 'Jump to 0:40', variant: 'outlined', size: 'small', onClick: () => handle.seek(40) }));
          r.appendChild(createMudButton({ text: 'Play a break now (live "Go to break")', variant: 'outlined', size: 'small', onClick: () => handle.playBreak({ ads: [{ id: 'live1', type: 'image', src: adImage('sponsor-two.svg'), alt: 'Live break ad', duration: 4, skipAfter: null }] }) }));
          r.appendChild(createMudButton({ text: 'Skip ad', variant: 'text', size: 'small', onClick: () => handle.skipAd() }));
          return r;
        }),
        code: `import { use, createComponent } from 'mudtail';
          import video from 'mudtail/video/player';   // public pages: the player-only edition

          use(video);
          const player = createComponent('video-player', document.querySelector('#player'), {
            src: 'https://cdn.example.com/v/123/master.m3u8',   // MP4, .m3u8 (HLS) or .mpd (DASH)
            poster: '/v/123/poster.jpg',
            captions: [{ src: '/v/123/ar.vtt', srclang: 'ar', label: 'العربية', default: true }],
            adPlanSrc: '/api/ads/plan?video=123&section=sports',  // or adPlan: { breaks: [ … ] }
            autoplay: 'muted',                                   // starts muted when half on screen
            reportUrl: '/api/ads/events', consent: { ads: false },
          }, {
            ad: (e) => console.log(e.event, e.breakId, e.adId),   // breakStart, impression, quartiles, skip, click …
          });
          // player.setConsent({ ads: true }) once the CMP says yes; player.playBreak({ ads }) for a live break`,
      },
      {
        title: 'DASH, with a video ad only',
        description: 'The same player on a DASH stream (dash.js is fetched only now). A plan can be one break: here a skippable video ad at the start.',
        mount: mountPlayer({ src: SOURCES.dash, title: 'Big Buck Bunny (DASH)', adPlan: { breaks: [{ id: 'pre', offset: 'start', ads: [{ id: 'v', type: 'video', sources: [{ src: AD_VIDEO, type: 'video/mp4' }], skipAfter: 2, clickUrl: 'https://example.com/' }] }] } }),
        code: `createComponent('video-player', host, {
            src: 'https://cdn.example.com/v/123/manifest.mpd',
            adPlan: { breaks: [{ id: 'pre', offset: 'start', ads: [
              { id: 'v', type: 'video', sources: [{ src: '/ads/spot.mp4', type: 'video/mp4' }], skipAfter: 2, clickUrl: 'https://advertiser.example/' },
            ] }] },
          });`,
      },
      {
        title: 'Google video ads (IMA)',
        description: 'An ad of type <code>ima</code> asks Google Ad Manager (or any VAST tag) for the ad. Google\'s IMA SDK is fetched from Google only for a plan with such an ad, as the player nears the screen, and only with <code>consent.ads</code>; it draws its own countdown and skip button. An ad marked <code>fallbackOnly</code> plays when the ad before it could not be shown: no fill, an ad blocker, no consent or no answer within 8 s. This player contacts Google for its public <em>test</em> ads: one before the video, and at 0:20 a tag with no ad, so our own ad stands in.',
        mount: mountPlayer({ src: SOURCES.hls, title: 'Sample stream with Google test ads', adPlan: googlePlan(), consent: { ads: true } }),
        code: `createComponent('video-player', host, {
            src: 'https://cdn.example.com/v/123/master.m3u8',
            consent: { ads: cmpAllowsAds },   // without it Google is never contacted, and the fallback plays
            adPlan: { breaks: [{ id: 'pre', offset: 'start', ads: [
              { id: 'g', type: 'ima', tagUrl: 'https://pubads.g.doubleclick.net/gampad/ads?iu=/1234/video&output=vast&…&correlator=[CACHEBUSTING]' },
              { id: 'house', type: 'image', fallbackOnly: true, src: '/ads/house.webp', alt: 'Subscribe', duration: 5 },
            ] }] },
          });`,
      },
      {
        title: 'Ad-break editor',
        description: 'Add breaks with the buttons under the video (mid-rolls and overlays go at the playhead), drag them on the timeline or move them with the arrow keys, and fill each break in the panel. Saving is blocked while the problems list under the timeline is not empty. <strong>Preview</strong> plays the plan in the real player with tracking off. Here <strong>Save</strong> writes the plan below; a Blazor page sends it to the Ads Server.',
        mount: (el) => {
          ensure();
          const host = document.createElement('div');
          host.style.minHeight = '640px';
          host.style.border = '1px solid var(--mud-palette-lines-default)';
          host.style.borderRadius = '8px';
          host.style.overflow = 'hidden';
          const out = document.createElement('pre');
          out.className = 'cp-tree-log';
          out.style.maxHeight = '220px';
          out.style.overflow = 'auto';
          out.textContent = 'The saved plan appears here.';
          let editor = null;
          editor = createComponent('video-ad-editor', host, { video: SOURCES.hls, plan: samplePlan(), title: 'Sample stream', mediaPicker: true }, {
            save: ({ json }) => { out.textContent = json; },
            // A Blazor page opens the Media library here and answers with completePick(requestId, media).
            pickmedia: ({ requestId, accept }) => {
              const url = prompt(`Media library stand-in (${accept}): paste a URL`, accept.startsWith('video') ? AD_VIDEO : adImage('sponsor-two.svg'));
              editor.completePick(requestId, url ? { url, alt: 'Picked from the library' } : null);
            },
          });
          el.append(host, out);
          return () => editor.dispose();
        },
        code: `import video from 'mudtail/video';   // admin pages: player + editor
          use(video);
          const editor = createComponent('video-ad-editor', host, {
            video: '/v/123/master.m3u8', plan: savedPlan, policy: siteSettings, mediaPicker: true,
          }, {
            save: ({ json }) => fetch('/api/ads/videos/123/plan', { method: 'PUT', body: json, headers: { 'Content-Type': 'application/json' } }),
            pickmedia: ({ requestId, accept }) => openMediaLibrary(accept).then((m) => editor.completePick(requestId, m)),
          });
          // editor.getPlan(), .setPlan(p), .setVideo(url), .save(), .undo(), .redo(), .isDirty(), .preview()`,
      },
      {
        title: 'Markup and Razor',
        description: 'Server-rendered pages need no script of their own: the <code>data-mud="video"</code> behaviour creates the player. Events bubble from the element as <code>video:ad</code>, <code>video:ended</code> …',
        html: `<div data-mud="video" data-src="https://cdn.example.com/v/123/master.m3u8" data-title="Match highlights"
               data-ad-plan-src="/api/ads/plan?video=123&amp;section=sports" data-autoplay="muted" data-report-url="/api/ads/events"></div>`,
        mount: (el) => { el.innerHTML = '<p class="cp-tree-log">(markup sample: see the code below)</p>'; },
        language: 'HTML / Razor',
      },
      {
        title: 'Blazor',
        description: 'Load the plugin once, then create the player (or the editor) like any MudTail component. Public pages load <code>mudtail.video.player.js</code> (about 16 KB gzipped); admin pages load <code>mudtail.video.js</code>. Both register the same <code>video</code> plugin, so load one per page.',
        code: `@inject IJSRuntime JS
          <div @ref="host"></div>

          @code {
              ElementReference host;
              IJSObjectReference? player;

              protected override async Task OnAfterRenderAsync(bool firstRender)
              {
                  if (!firstRender) return;
                  var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
                  await mud.InvokeAsync<JsonElement>("loadPlugin", "./_content/MudTail/mudtail.video.player.js");
                  player = await mud.InvokeAsync<IJSObjectReference>("create", "video-player", host, new {
                      src = Video.Url, poster = Video.Poster, adPlanSrc = $"/api/ads/plan?video={Video.Id}",
                      autoplay = "muted", reportUrl = "/api/ads/events", consent = new { ads = Consent.Ads },
                  }, DotNetObjectReference.Create(this));
              }

              [JSInvokable] public Task OnMudEvent(string name, JsonElement payload) => Task.CompletedTask;

              public async ValueTask DisposeAsync() { if (player is not null) await player.InvokeVoidAsync("dispose"); }
          }`,
        language: 'Razor',
      },
    ],
    api: [
      { title: 'video-player options', rows: [
        ['src', 'A URL, <code>{ src, type }</code> or a list of them. <code>.m3u8</code> plays through hls.js (native HLS on iPhone), <code>.mpd</code> through dash.js, the rest natively.'],
        ['adPlan | adPlanSrc', 'The ad plan, or a URL that returns it (204/404 = no ads).'],
        ['autoplay', '<code>\'none\'</code> (default), <code>\'muted\'</code> (starts muted when half on screen, pauses when scrolled away), <code>\'sound\'</code>.'],
        ['poster, title, captions, loop, startAt, controls', 'Captions are WebVTT tracks <code>{ src, srclang, label, default }</code>, drawn in MudTail\'s caption box.'],
        ['reportUrl, consent, tracking, videoId', 'Batched first-party reporting and ad beacons, only with <code>consent.ads</code>, which Google ads need too. The impressions and clicks of the Ads Server\'s own ads (ids like <code>video:12</code>) are counted without it, with nothing about the viewer; <code>tracking: false</code> turns them off and shows a placeholder for Google ads (previews).'],
        ['policy', 'Overrides the plan\'s policy: <code>minGap</code> (120 s), <code>skipAfter</code> (5 s), <code>maxNonSkippable</code> (30 s), <code>maxPodLength</code> (90 s), <code>seek</code> (<code>last</code> | <code>all</code> | <code>none</code>).'],
      ] },
      { title: 'Player methods and events', rows: [
        ['play(), pause(), toggle(), seek(t), mute(bool)', 'Playback. Seeking is off while a linear ad plays; pausing is always allowed.'],
        ['skipAd(), playBreak({ ads }), setConsent({ ads }), setSource({ src, adPlan })', 'Ads and sources.'],
        ['getState()', '<code>{ time, duration, paused, muted, inAd, live }</code>.'],
        ['events', '<code>ready</code>, <code>play</code>, <code>pause</code>, <code>ended</code>, <code>error</code>, and <code>ad</code> with <code>event</code>: breakStart, impression, start, firstQuartile, midpoint, thirdQuartile, complete, skip, close, click, pause, resume, error, breakEnd.'],
      ] },
      { title: 'video-ad-editor', rows: [
        ['options', '<code>video</code>, <code>poster</code>, <code>plan</code>, <code>policy</code> (for validation), <code>title</code>, <code>mediaPicker</code>.'],
        ['methods', '<code>getPlan()</code>, <code>getPlanJson()</code>, <code>setPlan()</code>, <code>setVideo(url)</code>, <code>save()</code> (returns the problems), <code>undo()</code>, <code>redo()</code>, <code>isDirty()</code>, <code>select(id)</code>, <code>preview()</code>, <code>completePick(requestId, media)</code>.'],
        ['events', '<code>change</code>, <code>save</code> (<code>{ plan, json }</code>), <code>pickmedia</code> (<code>{ requestId, breakId, adIndex, accept }</code>), <code>error</code>.'],
      ] },
      { title: 'Ad plan', rows: [
        ['type, version, policy', '<code>mudtail-ad-plan</code>, <code>1</code>; the Ads Server writes its settings into <code>policy</code>.'],
        ['breaks[]', '<code>id</code>, <code>offset</code> (<code>start</code>, <code>end</code>, seconds, <code>m:ss</code>, <code>NN%</code>), <code>kind</code> (<code>linear</code> | <code>overlay</code>), overlays: <code>duration</code>, <code>place</code>, <code>size</code>.'],
        ['ads[]', '<code>type</code> (image, gif, video, html, ima), <code>src</code> / <code>sources</code> / <code>html</code> / <code>tagUrl</code> (ima), <code>fallbackOnly</code> (plays only if the ad before it could not be shown), <code>alt</code>, <code>duration</code>, <code>skipAfter</code> (null = not skippable), <code>clickUrl</code>, <code>label</code>, <code>advertiser</code>, <code>tracking</code>, <code>slot</code> + <code>weight</code> (rotation), <code>startAt</code> / <code>endAt</code> (flight).'],
      ] },
    ],
  }),
};
