// Shared naming rules for the dependency-map tools.
// Each rule maps something found in code (a folder name, a package id, a route, an event prefix)
// to a node id in src/data/dependency-map/graph.json.

/** Module node ids, as used in graph.json. */
export const MODULE_IDS = [
	'site', 'readers', 'elsa', 'contentdesigner', 'newsroom', 'ai', 'seo', 'content',
	'impersonation', 'tasks', 'shifts', 'storage', 'keywords', 'taxonomies', 'dynamicfields', 'organization',
];

/**
 * Folder name -> module id. Accepts the local layout (`Module.Content`) and the GitHub clone
 * layout (`modularblazor.module.content`). Worktrees such as `Module.Content-fix` are ignored.
 */
export function moduleIdFromFolder(name) {
	const m = /^(?:modularblazor\.)?module\.([a-z]+)$/i.exec(name);
	if (!m) return null;
	const id = m[1].toLowerCase();
	return MODULE_IDS.includes(id) ? id : null;
}

/** `soft.square.net.Organization.Contracts` -> `organization`. Platform packages return null. */
export function moduleIdFromPackage(packageId) {
	const m = /^soft\.square\.net\.([A-Za-z]+)\./.exec(packageId);
	if (!m) return null;
	const id = m[1].toLowerCase();
	return MODULE_IDS.includes(id) ? id : null;
}

/** First segment after `api/` -> node id. `identity` belongs to the WebApi host. */
export function nodeIdFromRoute(segment) {
	const s = segment.toLowerCase();
	if (s === 'identity') return 'host';
	return MODULE_IDS.includes(s) ? s : null;
}

/** Event type prefix (`org.unit-moved.v1` -> `org`) -> publishing module. */
const EVENT_PREFIX = { org: 'organization' };
export function moduleIdFromEventPrefix(prefix) {
	const p = prefix.toLowerCase();
	const id = EVENT_PREFIX[p] ?? p;
	return MODULE_IDS.includes(id) ? id : null;
}

/** Event constant class stem (`OrgEvents`, `ContentEventTypes`) -> publishing module. */
const EVENT_CLASS = { org: 'organization', newsroom: 'newsroom' };
export function moduleIdFromEventClass(stem) {
	const s = stem.toLowerCase();
	const id = EVENT_CLASS[s] ?? s;
	return MODULE_IDS.includes(id) ? id : null;
}

/** Picker capability -> the module that supplies the dialog. */
export const PICKER_OWNER = { asset: 'storage', keyword: 'keywords', concept: 'keywords', term: 'taxonomies', user: 'organization' };
