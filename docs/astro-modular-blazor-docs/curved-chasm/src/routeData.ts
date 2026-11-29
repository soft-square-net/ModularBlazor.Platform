import { defineRouteMiddleware } from '@astrojs/starlight/route-data';

// Keeps the generated "App Classes Structure" tree (tools/ClassDocs) small on every page.
// Rendering the full tree into each page would repeat thousands of links in every page's HTML, so each page shows:
// the tree's overview link, a link per repository, and, inside the current repository, a link per project except the
// current project, which keeps its namespaces and classes.

type Entry = { type: 'link'; label: string; href: string; isCurrent: boolean; badge?: unknown; attrs: Record<string, unknown> }
	| { type: 'group'; label: string; entries: Entry[]; collapsed: boolean; badge?: unknown };

const TREE = 'classes';

export const onRequest = defineRouteMiddleware((context) => {
	const route = context.locals.starlightRoute;
	const path = context.url.pathname.endsWith('/') ? context.url.pathname : context.url.pathname + '/';
	const prefix = path.startsWith('/ar/') ? '/ar' : '';
	const root = `${prefix}/${TREE}/`;

	const sidebar = route.sidebar as Entry[];
	const tree = sidebar.find((e) => e.type === 'group' && e.entries.some((c) => c.type === 'link' && c.href === root));
	if (!tree || tree.type !== 'group') return;

	const [currentRepo, currentProject] = path.startsWith(root) ? path.slice(root.length).split('/') : [];

	tree.entries = tree.entries.map((repo) => {
		if (repo.type !== 'group') return repo;
		const repoSlug = segment(repo, root, 0);
		if (!repoSlug || repoSlug !== currentRepo) return link(repo.label, `${root}${repoSlug}/`, path);
		repo.entries = repo.entries.map((project) => {
			if (project.type !== 'group') return project;
			const projectSlug = segment(project, root, 1);
			return projectSlug && projectSlug !== currentProject ? link(project.label, `${root}${repoSlug}/${projectSlug}/`, path) : project;
		});
		return repo;
	});

	// The class pages are English only (src/integrations/class-docs-ar-redirects.mjs): on Arabic pages, link straight
	// to the English page rather than to its redirect. The tree's Arabic overview is kept.
	if (prefix) retarget(tree.entries, root, `/${TREE}/`);
});

function retarget(entries: Entry[], from: string, to: string) {
	for (const entry of entries) {
		if (entry.type === 'group') retarget(entry.entries, from, to);
		else if (entry.href.startsWith(from) && entry.href !== from) entry.href = to + entry.href.slice(from.length);
	}
}

/** The path segment (0 = repository, 1 = project) shared by the links in a group. */
function segment(group: Entry, root: string, index: number): string | undefined {
	const stack = [group];
	while (stack.length) {
		const entry = stack.pop()!;
		if (entry.type === 'link') {
			if (entry.href.startsWith(root)) {
				const value = entry.href.slice(root.length).split('/')[index];
				if (value) return value;
			}
		} else stack.push(...entry.entries);
	}
	return undefined;
}

function link(label: string, href: string, path: string): Entry {
	return { type: 'link', label, href, isCurrent: href === path, attrs: {} };
}
