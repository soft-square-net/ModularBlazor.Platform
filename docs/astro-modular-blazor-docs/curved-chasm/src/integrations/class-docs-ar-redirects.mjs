// The generated class pages (tools/ClassDocs) are English only. Starlight still renders an Arabic fallback copy of
// every one under /ar/classes/, which doubles the site's size. After the build this replaces each copy with a small
// page that redirects to the English page, so links, bookmarks and the language picker keep working.
// The tree's Arabic overview (/ar/classes/) is a real translated page and is kept.
import { readdir, writeFile } from 'node:fs/promises';
import { join, relative, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

/** @param {{ tree?: string, locale?: string }} [options] */
export default function classDocsArabicRedirects({ tree = 'classes', locale = 'ar' } = {}) {
	return {
		name: 'class-docs-ar-redirects',
		hooks: {
			'astro:build:done': async ({ dir, logger }) => {
				const outDir = fileURLToPath(dir);
				const root = join(outDir, locale, tree);
				let count = 0;
				for (const file of await walk(root)) {
					if (!file.endsWith(`${sep}index.html`)) continue;
					const rel = relative(root, file).split(sep).slice(0, -1).join('/');
					if (!rel) continue; // the translated overview
					await writeFile(file, stub(`/${tree}/${rel}/`));
					count++;
				}
				logger.info(`${count} Arabic class pages replaced by redirects to the English pages`);
			},
		},
	};
}

async function walk(dir) {
	let entries;
	try {
		entries = await readdir(dir, { withFileTypes: true });
	} catch {
		return [];
	}
	const files = [];
	for (const entry of entries) {
		const path = join(dir, entry.name);
		if (entry.isDirectory()) files.push(...(await walk(path)));
		else files.push(path);
	}
	return files;
}

function stub(href) {
	return `<!doctype html><html lang="ar" dir="rtl"><head><meta charset="utf-8"><title>${href}</title>` +
		`<meta name="robots" content="noindex"><link rel="canonical" href="${href}">` +
		`<meta http-equiv="refresh" content="0; url=${href}">` +
		`<script>location.replace(${JSON.stringify(href)} + location.hash)</script></head>` +
		`<body><p>توثيق الأصناف بالإنجليزية فقط. <a href="${href}">افتح الصفحة الإنجليزية</a>.</p></body></html>\n`;
}
