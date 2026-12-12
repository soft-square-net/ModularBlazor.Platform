// "Export player" needs the text of the standalone player. In the demo it is read from the build output, so run
// `npm run build:xr` once; without it the export says so.
const built = import.meta.glob('../../dist/mudtail.xr.embed.js', { query: '?raw', import: 'default' });

export async function embedScript() {
  const load = Object.values(built)[0];
  if (!load) throw new Error('dist/mudtail.xr.embed.js is not built (npm run build:xr)');
  return load();
}
