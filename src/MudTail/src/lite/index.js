// MudTail lite: the core JavaScript only (built to dist/mudtail.lite.js). It is the counterpart of mudtail.lite.css:
// the theme, i18n and direction, icons, the declarative behaviours (data-mud), the plugin system, the button, the
// tooltip and the form validators. Nothing else is in it. Every other part is an opt-in plugin in ./plugins
// (built to dist/lite/plugins/<name>.js), brought in with one import, e.g. import 'mudtail/lite/datatable'.
// A plugin's exports are the same names the full build (src/index.js) exports for that part; richtext is the exception,
// as the full build does not export it.
//
// Adding a plugin: (1) write src/lite/plugins/<name>.js, re-exporting from the part's module (see the others);
// (2) run `npm run build:lite`: the build finds every file in plugins/ and writes dist/lite/plugins/<name>.js;
// (3) import 'mudtail/lite/<name>' (package.json maps ./lite/* to that file). The CSS plugin of the same name, if
// there is one, is brought in by the matching line in src/styles/lite/mudtail.lite.scss.
//
// Use it from a bundler (import { t, use } from 'mudtail/lite') or load it with a plain module import in the page.
// The same module instance is shared by the plugins, so theme, locale, icons and behaviours are one set of state.

// Beyond mudtail.lite.css, the lightbox and the reveal animation (data-mud-reveal) use the public-site pack's rules:
// Also needs stylesheets: site (only on pages that use those two)
//
// Also see each plugin's header: it names the other parts' stylesheets a part needs (checked by classes.test.js).

// Theme: runtime palette, dark mode, and export of the current tokens
export {
  DEFAULT_THEME,
  initTheme,
  getTheme,
  updateTheme,
  applyTheme,
  generateScssExport,
  generateCssExport,
} from '../core/theme.js';

// Design tokens: palette presets, elevation shadows, contrast and colour helpers
export {
  PALETTE_PRESETS,
  getElevationShadow,
  generateExportableCss,
  generateTailwindConfigSnippet,
  hexToRgb,
  isValidHex,
  normalizeHex,
  getContrastRatio,
  createCustomPalette,
} from '../core/theme-tokens.ts';

// Form validation rules
export * from '../core/form-validators.ts';

// GSAP animation helpers used by the core (the ripple) and by the plugins (the drawer, tabs, accordion, dialog)
export {
  createRipple,
  animateDrawer,
  animateDialog,
  animateTabSlider,
  animateAccordion,
  showToast,
} from '../core/animations.js';

// Internationalisation: messages, locale (sets lang + dir), plural forms, formatting, data-i18n markup
export {
  t, addMessages, setLocale, getLocale, preferredLocale, availableLocales, isRtlLocale, hasMessage, onLocaleChange,
  formatNumber, formatDate, formatRelativeTime, translateElement, setNumerals, getNumerals, intlLocale, localizeDigits,
} from '../core/i18n.js';
import { addMessages as registerMessages } from '../core/i18n.js';
import arabic from '../locales/ar.js';
registerMessages('ar', arabic); // MudTail's own UI in Arabic

// Writing direction (LTR / RTL)
export { getDirection, isRtl, setDirection, toPhysicalSide } from '../core/direction.js';

// Declarative behaviours for rendered markup (data-mud="…", data-mud-reveal)
export { autoInit, registerBehavior, unregisterBehavior, attachBehavior, behaviorNames } from '../behaviors/autoInit.js';
export { openLightbox } from '../behaviors/lightbox.js';
export { prefersReducedMotion } from '../behaviors/motion.js';

// Icons
export { getIconSvg, registerIcons, unregisterIcons, hasIcon } from '../core/icons.js';

// Button and tooltip
export { createMudButton } from '../components/MudButton.js';
export { attachTooltip } from '../components/MudTooltip.js';

// Plugins: your own components, behaviours, icons, texts, styles and tokens, for vanilla JS and Blazor alike
export {
  MUDTAIL_VERSION, PluginError, definePlugin, use, usePlugins, loadPlugin, removePlugin, getPlugin, hasPlugin, listPlugins,
  registerComponent, createComponent, hasComponent, componentNames as pluginComponentNames, pluginTailwindCss,
  setPluginStyleLayer, satisfies,
} from '../core/plugins.js';

import { setPluginHost } from '../core/plugins.js';
import * as mudtail from './index.js';
setPluginHost(mudtail); // runtime-loaded plugins get the lite API as ctx.mudtail
