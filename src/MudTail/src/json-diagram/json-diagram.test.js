import { test } from 'node:test';
import assert from 'node:assert/strict';
import { jsonDiagram, JSON_DIAGRAM_VERSION } from './plugin-core.js';
import { JSON_AR, JSON_EN } from './messages.js';
import { validatePlugin } from '../core/plugin-tokens.js';

test('the plugin definition is valid and named like its package entry', () => {
  validatePlugin(jsonDiagram);
  assert.equal(jsonDiagram.name, 'json-diagram');
  assert.equal(jsonDiagram.version, JSON_DIAGRAM_VERSION);
  assert.ok(jsonDiagram.components['json-diagram']);
});

test('every English text has an Arabic text, with the same placeholders', () => {
  assert.deepEqual(Object.keys(JSON_AR).sort(), Object.keys(JSON_EN).sort());
  for (const key of Object.keys(JSON_EN)) {
    const holes = (s) => (s.match(/\{\w+\}/g) ?? []).sort().join();
    assert.equal(holes(JSON_AR[key]), holes(JSON_EN[key]), key);
  }
});
