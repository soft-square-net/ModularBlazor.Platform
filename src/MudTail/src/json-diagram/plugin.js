// MudTail JSON Diagram Viewer: the plugin with its styles inside, for pages that load it as one file. It adds
//   component   json-diagram   the viewer
//   API         getPlugin('json-diagram'): create
//
//   import { use } from 'mudtail';  import jsonDiagram from 'mudtail/json-diagram';  use(jsonDiagram);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.json-diagram.js");

import css from '../styles/packs/json-diagram.scss?inline';
import { jsonDiagram } from './plugin-core.js';

export default { ...jsonDiagram, styles: css };
