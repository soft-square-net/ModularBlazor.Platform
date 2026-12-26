// The style tokens' rules (_style-tokens.scss) and the pack public pages load. Plain Node, no npm install.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = (path) => readFileSync(new URL(path, import.meta.url), 'utf8');

test('radius, shadow and text-shadow have a rule per value at every breakpoint, and a rounded figure rounds its picture', () => {
  const pack = read('../../../../modules/client/UI.MudTail/wwwroot/css/packs/editorial.min.css');
  const { tokens } = JSON.parse(read('../../design-tokens.json'));
  const property = { radius: 'border-radius', shadow: 'box-shadow', textShadow: 'text-shadow' };
  for (const [token, css] of Object.entries(property)) {
    const attribute = token === 'textShadow' ? 'text-shadow' : token;
    for (const s of ['', '-sm', '-md', '-lg', '-xl'])
      for (const v of tokens[token].values)
        assert.match(pack, new RegExp(`\\[data-mb-${attribute}${s}="?${v}"?\\]\\{${css}:var\\(--mb-${attribute}-${v}\\)`), `${attribute}${s}=${v}`);
  }
  assert.match(pack, /\[data-mb-radius\][^{}]*>picture>img[^{}]*\{border-radius:inherit/);
});

test('a full-width picture is never wider than its line, at every breakpoint', () => {
  // After the block's own rule, with its specificity: `full` lifts a block's limit, and a picture gets it back.
  assert.match(read('./_style-tokens.scss'),
    /\[data-mb-width#\{\$s\}="full"\] \{[^}]*max-inline-size: none;[^}]*\}[\s\S]*?:where\(img, video, audio, iframe\)\[data-mb-width#\{\$s\}="full"\] \{ max-inline-size: 100%; \}/);

  const pack = read('../../../../modules/client/UI.MudTail/wwwroot/css/packs/editorial.min.css');
  for (const s of ['', '-sm', '-md', '-lg', '-xl']) {
    const block = pack.indexOf(`[data-mb-width${s}=full]{inline-size:auto`);
    const media = pack.indexOf(`:where(img,video,audio,iframe)[data-mb-width${s}=full]{max-inline-size:100%`);
    assert.ok(block >= 0 && media > block, `data-mb-width${s}`);
  }
});
