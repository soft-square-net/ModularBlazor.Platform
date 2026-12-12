import 'mudtail/mudtail.lite.css';
import 'mudtail/lite/plugins/tabs.css';
import { MudTabs } from 'mudtail/lite/tabs';

const tabs = new MudTabs({
  tabs: [
    { id: 'news', label: 'News', content: 'Ferries are running again.' },
    { id: 'sport', label: 'Sport', content: 'The derby ends in a draw.' },
    { id: 'culture', label: 'Culture', content: 'A new gallery opens on Friday.' },
  ],
});

document.getElementById('tabs').append(tabs.getElement());
