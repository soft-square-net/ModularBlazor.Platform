import 'mudtail/mudtail.lite.css';
import { autoInit, getIconSvg, validateEmail } from 'mudtail/lite';

document.querySelectorAll('[data-icon]').forEach((el) => { el.innerHTML = getIconSvg(el.dataset.icon, 18); });

autoInit(); // starts every data-mud behaviour on the page, now and for markup added later

const email = document.getElementById('email');
const help = document.getElementById('email-help');

document.getElementById('sign-up').addEventListener('submit', (e) => {
  e.preventDefault();
  const { isValid, error } = validateEmail(email.value);
  email.parentElement.classList.toggle('mud-input-error', !isValid);
  help.classList.toggle('error', !isValid);
  help.textContent = isValid ? 'Looks good.' : error;
});
