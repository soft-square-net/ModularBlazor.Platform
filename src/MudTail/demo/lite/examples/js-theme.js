import 'mudtail/mudtail.lite.css';
import { createMudButton, getTheme, initTheme, PALETTE_PRESETS, updateTheme } from 'mudtail/lite';

initTheme();

const dark = document.getElementById('dark');
const radius = document.getElementById('radius');

dark.addEventListener('change', () => updateTheme({ isDark: dark.checked }));
radius.addEventListener('input', () => updateTheme({ borderRadius: Number(radius.value) }));

for (const { name, primary, secondary } of Object.values(PALETTE_PRESETS)) {
  document.getElementById('presets').append(
    createMudButton({ text: name, variant: 'outlined', size: 'small', onClick: () => updateTheme({ primary, secondary }) }),
  );
}

const show = () => { dark.checked = getTheme().isDark; radius.value = getTheme().borderRadius; };
window.addEventListener('mud-theme-changed', show); // also raised when other code changes the theme
show();
