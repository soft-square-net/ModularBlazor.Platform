import 'mudtail/mudtail.lite.css';
import { addMessages, formatDate, formatNumber, getDirection, onLocaleChange, setLocale, t, translateElement } from 'mudtail/lite';

addMessages('ar', {
  'story.title': 'الميناء يفتح أبوابه من جديد',
  'story.lead': 'عادت العبارات إلى العمل بعد أسبوع من الإصلاحات.',
  'story.views': '{count} مشاهدة',
});

function render() {
  translateElement(document.body); // fills every data-i18n element; the English markup is the default
  const views = t('story.views', { count: formatNumber(12840) }, '{count} views');
  document.getElementById('meta').textContent = `${formatDate('2026-12-12')} · ${views} · dir="${getDirection()}"`;
}

document.querySelectorAll('[data-locale]').forEach((button) => {
  button.addEventListener('click', () => setLocale(button.dataset.locale)); // sets lang and dir on <html>
});
onLocaleChange(render);
render();
