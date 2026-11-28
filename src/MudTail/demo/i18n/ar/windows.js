// Arabic: the Windows page and the diff example of the Code editor page.
export default {
  messages: {
    Windows: 'النوافذ',
    '<code>openWindow</code> opens a non-modal window: drag it by its title bar, resize it from any edge or corner, minimise it to the taskbar, maximise and restore it. Any number can be open, and a click brings one to the front. <code>MudDialog</code> stays the modal dialog. Module dialogs open as windows from Blazor with <code>DialogOptions.Window</code>.':
      'تفتح <code>openWindow</code> نافذة غير مشروطة: اسحبها من شريط عنوانها، وغيّر حجمها من أي حافة أو زاوية، وصغّرها إلى شريط المهام، وكبّرها واستعِدها. يمكن فتح أي عدد منها، والنقر على إحداها يقدّمها إلى الأمام. ويبقى <code>MudDialog</code> هو الحوار المشروط. وتُفتح حوارات الوحدات نوافذَ من Blazor عبر <code>DialogOptions.Window</code>.',
    'Several windows at once': 'عدة نوافذ في وقت واحد',
    'Open two or three, type in one, click another: each stays usable. Switch the page to Arabic: new windows cascade from the right, open ones mirror, and the buttons sit on the left of the title bar. Switch to dark mode: windows follow the theme.':
      'افتح اثنتين أو ثلاثًا، واكتب في واحدة، وانقر أخرى: تبقى كل منها قابلة للاستخدام. حوّل الصفحة إلى العربية: تتدرّج النوافذ الجديدة من اليمين، وتنعكس المفتوحة، وتنتقل الأزرار إلى يسار شريط العنوان. وانتقل إلى الوضع الداكن: تتبع النوافذ السمة.',
    'The taskbar in a slot of the shell': 'شريط المهام في موضع من الواجهة',
    'Without a slot the taskbar floats at the bottom of the page while a window is open. A layout gives it a place with <code>setTaskbar(element)</code>, e.g. in its footer.':
      'من دون موضع يطفو شريط المهام أسفل الصفحة ما دامت نافذة مفتوحة. ويمنحه التخطيط مكانًا عبر <code>setTaskbar(element)</code>، في تذييله مثلًا.',
    'From Blazor: a module dialog as a window': 'من Blazor: حوار وحدة في نافذة',
    'Open a notes window': 'افتح نافذة ملاحظات',
    'Open a code editor window': 'افتح نافذة محرر الشيفرة',
    'Open a diff window': 'افتح نافذة مقارنة',
    'Close all': 'أغلق الكل',
    'Notes {n}': 'ملاحظات {n}',
    'Compare versions': 'مقارنة الإصدارات',
    'Version 3': 'الإصدار 3',
    'Version 4': 'الإصدار 4',
    'This window is non-modal: the page and the other windows stay usable. Drag it by its title bar, resize it from any edge, double-click the bar to maximise it.':
      'هذه النافذة غير مشروطة: تبقى الصفحة والنوافذ الأخرى قابلة للاستخدام. اسحبها من شريط عنوانها، وغيّر حجمها من أي حافة، وانقر الشريط مرتين لتكبيرها.',
    'Your note': 'ملاحظتك',
    'Type here, then click another window': 'اكتب هنا، ثم انقر نافذة أخرى',
    '{count} open: {titles}': 'المفتوح {count}: {titles}',
    'No windows open.': 'لا توجد نوافذ مفتوحة.',
    normal: 'عادية',
    minimized: 'مصغّرة',
    maximized: 'مكبّرة',
    'Show the taskbar in this slot': 'اعرض شريط المهام في هذا الموضع',
    'Back to the floating taskbar': 'عُد إلى شريط المهام العائم',
    'Open a window to see its button here.': 'افتح نافذة لترى زرّها هنا.',
    Keyboard: 'لوحة المفاتيح',
    'Screen readers': 'قارئات الشاشة',
    Manager: 'المدير',
    Tab: 'Tab',
    'Moves through the window and on to the page: windows never trap the focus (modal dialogs do)':
      'يتنقّل داخل النافذة ثم إلى الصفحة: لا تحبس النوافذ التركيز أبدًا (الحوارات المشروطة تحبسه)',
    'Arrow keys (title bar focused)': 'مفاتيح الأسهم (والتركيز على شريط العنوان)',
    'Move the window 10 px; with Ctrl, 50 px': 'تنقل النافذة 10 بكسل، ومع Ctrl ‏50 بكسل',
    'Shift + arrow keys': 'Shift مع مفاتيح الأسهم',
    'Resize it (from the bottom corner opposite the title)': 'تغيّر حجمها (من الزاوية السفلية المقابلة لبداية العنوان)',
    'Enter / Space (title bar)': 'Enter / مسافة (شريط العنوان)',
    'Maximise or restore': 'تكبير أو استعادة',
    'Puts a keyboard move back; closes the window only with <code>closeOnEscape</code> (its content keeps Escape)':
      'يعيد نقلًا بلوحة المفاتيح إلى مكانه؛ ولا يغلق النافذة إلا مع <code>closeOnEscape</code> (يبقى Escape لمحتواها)',
    'Alt + F6': 'Alt + F6',
    'The next window': 'النافذة التالية',
    'Taskbar: ← → Home End': 'شريط المهام: ← → Home End',
    'Between buttons; Enter restores a window, or minimises the active one': 'بين الأزرار؛ Enter يستعيد نافذة أو يصغّر النشطة',
    'Named by its title; the title bar describes its keys': 'اسمها عنوانها، وشريط العنوان يصف مفاتيحه',
    Taskbar: 'شريط المهام',
    '<code>role="toolbar"</code>, buttons with <code>aria-pressed</code> for the active window': '<code>role="toolbar"</code>، وأزرار تحمل <code>aria-pressed</code> للنافذة النشطة',
    Announcements: 'الإعلانات',
    'Minimised, maximised and restored, in a polite live region': 'التصغير والتكبير والاستعادة، في منطقة حيّة مهذّبة',
    'content: an element, HTML, or { getElement(), dispose() }': 'المحتوى: عنصر أو HTML أو { getElement(), dispose() }',
    'Pixels or CSS lengths; without x / y, windows cascade from the inline-start corner': 'بكسلات أو أطوال CSS؛ ومن دون x / y تتدرّج النوافذ من زاوية بداية السطر',
    'Default true, true, true, false': 'الافتراضي true وtrue وtrue وfalse',
    'Default false': 'الافتراضي false',
    'onClose returning false keeps the window open': 'إن أعادت onClose القيمة false بقيت النافذة مفتوحة',
    'Adds the behaviour to a frame the caller rendered (Blazor); never touches its children': 'تضيف السلوك إلى إطار رسمه المستدعي (Blazor)؛ ولا تمسّ عناصره الأبناء أبدًا',
    'Keeps Tab inside a modal dialog; returns release()': 'تُبقي Tab داخل حوار مشروط؛ وتعيد release()',

    'Frames the host renders (Blazor)': 'إطارات يرسمها المضيف (Blazor)',
    'Blazor renders its own frame (title bar, body, resize handles) and hands it to <code>getWindowManager().attach(frame, options)</code>, which sets only inline styles and <code>data-state</code> on it. Open two: both stay usable beside the windows above.':
      'يرسم Blazor إطاره بنفسه (شريط العنوان والمحتوى ومقابض تغيير الحجم) ويسلّمه إلى <code>getWindowManager().attach(frame, options)</code>، التي لا تضبط عليه سوى الأنماط المضمّنة و<code>data-state</code>. افتح اثنين: يبقى كلاهما قابلًا للاستخدام بجانب النوافذ أعلاه.',
    'Open a module window': 'افتح نافذة وحدة',
    'Module window {n}': 'نافذة وحدة {n}',
    'A frame rendered by the host (as Blazor does), adopted by the window manager.': 'إطار رسمه المضيف (كما يفعل Blazor)، وتبنّاه مدير النوافذ.',
    Done: 'تم',

    // Code editor: the diff example
    'Diff: two versions, side by side or inline': 'المقارنة: إصداران، جنبًا إلى جنب أو في سطر واحد',
    '<code>MudMonacoDiff</code> is Monaco’s diff editor, in the same chunk and theme. Switch between side by side and inline, jump between changes (inside the editor, F7 / Shift+F7 open Monaco’s accessible diff viewer). Monaco’s right-to-left support is limited, so the panes stay left-to-right in Arabic pages: the diff is for JSON and raw text, and a structured, localised diff shows it as its “Raw” tab. Until Monaco loads, and when it can’t, a plain unified diff shows.':
      '<code>MudMonacoDiff</code> هو محرر المقارنة في Monaco، في الجزء نفسه والسمة نفسها. بدّل بين جنبًا إلى جنب وفي سطر واحد، وتنقّل بين التغييرات (داخل المحرر يفتح F7 / Shift+F7 عارض المقارنة الميسَّر في Monaco). دعم Monaco للكتابة من اليمين إلى اليسار محدود، لذا تبقى الألواح من اليسار إلى اليمين في الصفحات العربية: المقارنة لـ JSON والنص الخام، والمقارنة المنظّمة المترجمة تعرضها في تبويب «الخام». وإلى أن يُحمَّل Monaco، أو إن تعذّر، تظهر مقارنة موحّدة بسيطة.',
  },
};
