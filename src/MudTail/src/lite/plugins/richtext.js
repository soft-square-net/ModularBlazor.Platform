// MudTail lite plugin: richtext (built to dist/lite/plugins/richtext.js). Import 'mudtail/lite/richtext'.
// The bundler entry (src/index.js) does not export the editor, so its page does not carry ProseMirror: this plugin is
// how a bundler app gets it. The exports are those of the 'richtext' area, which the Blazor build loads on first use.
export * from '../../areas/richtext.js';
