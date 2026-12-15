import 'mudtail/mudtail.lite.css';
import 'mudtail/lite/plugins/dialogs.css'; // the dialog is styled here; the tooltip is in the core
import { attachTooltip } from 'mudtail/lite';
import { confirmDialog } from 'mudtail/lite/edit-form';

const button = document.getElementById('delete');

attachTooltip(button, 'You will be asked first', 'bottom');

button.addEventListener('click', async () => {
  const ok = await confirmDialog({ title: 'Delete the article?', message: 'Readers will no longer see it.', confirmText: 'Delete', color: 'error' });
  document.getElementById('answer').textContent = ok ? 'Deleted.' : 'Nothing was deleted.';
});
