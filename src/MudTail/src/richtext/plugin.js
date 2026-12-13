// MudTail RichText plugin: the rich text editor, installed like any MudTail plugin. It adds
//   component   rich-text          the editor
//   behaviour   data-mud="richtext" the editor on server-rendered or Razor markup (a textarea, or HTML)
//   API         getPlugin('richtext'): create, sanitize, levels …
//
//   const { default: richtext } = await import('mudtail/richtext');   // ProseMirror is downloaded here, not before
//   use(richtext);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.richtext.js");
//
// The built-in create('richText', …) of the Blazor build is the same editor, loaded by MudTail itself: a page that uses
// it needs no plugin, and using both downloads ProseMirror twice.

import css from '../styles/packs/richtext.scss?inline';
import { definition } from './plugin-core.js';

export default { ...definition, styles: css };
