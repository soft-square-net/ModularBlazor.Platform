import 'mudtail/mudtail.lite.css';
import { createMudButton, getIconSvg, initTheme, showToast } from 'mudtail/lite';

initTheme(); // restores the visitor's saved theme, or applies the default

document.getElementById('actions').append(
  createMudButton({
    text: 'Save',
    icon: getIconSvg('check', 16),
    onClick: () => showToast('Saved', 'success'),
  }),
  createMudButton({ text: 'Share', variant: 'outlined', icon: getIconSvg('share', 16) }),
);
