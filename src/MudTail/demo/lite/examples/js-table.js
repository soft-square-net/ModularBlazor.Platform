import 'mudtail/mudtail.lite.css';
import 'mudtail/lite/plugins/datatable.css';
import { MudDataTable } from 'mudtail/lite/datatable';

const table = new MudDataTable({
  caption: 'Articles',
  columns: [
    { key: 'title', field: 'Title', title: 'Title' },
    { key: 'section', field: 'Section', title: 'Section' },
    { key: 'views', field: 'Views', title: 'Views', type: 'number', format: 'integer' },
  ],
  data: [
    { id: 1, title: 'Harbour reopens', section: 'News', views: 12840 },
    { id: 2, title: 'Derby ends in a draw', section: 'Sport', views: 30412 },
    { id: 3, title: 'New gallery on Friday', section: 'Culture', views: 5120 },
  ],
});

document.getElementById('articles').append(table.getElement());
