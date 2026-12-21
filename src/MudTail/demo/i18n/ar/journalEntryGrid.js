// Arabic: Plugins ▸ Journal Entry Grid page (the grid's own texts come from the plugin's messages).
export default {
  messages: {
    'Journal Entry Grid': 'شبكة قيود اليومية',
    'A data-entry block for accounting screens, in the style of an Oracle Forms tabular form: one row per line of the entry, a marker on the current record, a list of accounts, checks on every row, and a balance before posting. Everything works from the keyboard, and in Arabic, right to left.':
      'كتلة إدخال بيانات لشاشات المحاسبة، على غرار النماذج الجدولية في Oracle Forms: صف لكل سطر من القيد، وعلامة على السجل الحالي، وقائمة بالحسابات، وتحقق من كل صف، وموازنة قبل الترحيل. ويعمل كل شيء من لوحة المفاتيح، وبالعربية من اليمين إلى اليسار.',
    'demo.je.hint': 'القيد غير متوازن. أضف سطر الضريبة (الحساب 2100، دائن 150.00) ثم رحّله.',
    'demo.je.save': 'save: عدد الأسطر المرسلة إلى خادمك {count}.',
    'demo.je.post': 'post: ‏{amount} في كل جانب.',
    'demo.je.invalid': 'invalid: عدد المشكلات {count}، والفرق {amount}.',
    'demo.je.readOnly': 'اجعله للقراءة فقط',
    'demo.je.editable': 'اسمح بالتعديل مجددًا',
    'demo.lines.hint': 'اكتب SRV-1 في عمود الصنف أو اضغط F9، ثم الكمية. الصافي والضريبة والإجمالي تُحسب لك.',
    'demo.lines.save': 'save: عدد الأسطر المرسلة إلى خادمك {count}.',
    'demo.lines.post': 'post: ‏الإجمالي {amount}.',

    'An entry to finish': 'قيد يحتاج إلى إكمال',
    'Type a code or press F9 for the list, Tab to the next field, Enter to go down. A row with both a debit and a credit, or an amount without an account, is marked as you type. <strong>Save</strong> takes an entry that does not balance yet; <strong>Post</strong> does not.':
      'اكتب رمزًا أو اضغط F9 لعرض القائمة، وTab للحقل التالي، وEnter للنزول. ويُعلَّم أثناء الكتابة الصف الذي فيه مدين ودائن معًا، أو مبلغ بلا حساب. يقبل <strong>الحفظ</strong> قيدًا لم يتوازن بعد، أما <strong>الترحيل</strong> فلا.',
    'Locked rows and read-only entries': 'الصفوف المقفلة والقيود للقراءة فقط',
    'A locked row can be read and copied, but not changed or deleted. A read-only entry locks every row and turns the actions off; the keys that move between rows still work.':
      'يمكن قراءة الصف المقفل ونسخه، لا تعديله أو حذفه. والقيد المخصص للقراءة فقط يقفل كل الصفوف ويوقف الإجراءات، وتبقى مفاتيح التنقل بين الصفوف تعمل.',
    'A long entry': 'قيد طويل',
    'The block shows <code>pageSize</code> rows and scrolls inside; the header and the totals stay in view. Page Up and Page Down move by one block.':
      'تعرض الكتلة عدد <code>pageSize</code> من الصفوف وتُمرَّر من داخلها، ويبقى الرأس والإجمالي ظاهرين. وينقلك Page Up وPage Down كتلة كاملة.',
    'The same checks without the grid': 'التحقق نفسه دون الشبكة',
    'For an import or a summary: plain rows in, the problems and the totals out.': 'لعملية استيراد أو ملخص: تُدخل صفوفًا عادية وتحصل على المشكلات والإجماليات.',
    'Load the plugin once, then create the grid from C#. Check the entry again on the server: these checks only help the person typing.':
      'حمّل الإضافة مرة واحدة ثم أنشئ الشبكة من C#. وتحقق من القيد مجددًا على الخادم: فهذا التحقق يساعد من يكتب فقط.',

    Keys: 'المفاتيح',
    'The next or previous field.': 'الحقل التالي أو السابق.',
    'The same field on the next or previous row. Enter on the last row adds a row.': 'الحقل نفسه في الصف التالي أو السابق. ويضيف Enter في الصف الأخير صفًا جديدًا.',
    'One block of rows up or down; also Ctrl + ↑ and Ctrl + ↓.': 'كتلة من الصفوف إلى أعلى أو أسفل؛ وكذلك Ctrl + ↑ وCtrl + ↓.',
    'A new row under the current one.': 'صف جديد تحت الصف الحالي.',
    'Delete the current row.': 'حذف الصف الحالي.',
    'The list of accounts.': 'قائمة الحسابات.',
    'Save.': 'حفظ.',

    '<code>{ code, name }</code> for every account that can be used. Without it, codes are not checked and there is no list.':
      '<code>{ code, name }</code> لكل حساب يمكن استخدامه. ومن دونه لا يُتحقق من الرموز ولا توجد قائمة.',
    '<code>{ id?, account, accountName?, description?, debit?, credit?, locked? }</code>. Amounts are numbers.':
      '<code>{ id?, account, accountName?, description?, debit?, credit?, locked? }</code>. والمبالغ أرقام.',
    'How many rows the block shows, and how far Page Up and Page Down go (default 8).': 'عدد الصفوف التي تعرضها الكتلة، ومقدار انتقال Page Up وPage Down (الافتراضي 8).',
    'Decimals of the currency (default 2).': 'عدد المنازل العشرية للعملة (الافتراضي 2).',
    'A read-only entry; <code>false</code> for no Post button; the name screen readers give the grid.':
      'قيد للقراءة فقط؛ و<code>false</code> لإخفاء زر الترحيل؛ والاسم الذي تقرؤه قارئات الشاشة للشبكة.',

    "<code>{ rows, totals }</code>, after the checks. Answer with <code>markSaved()</code> or <code>markPosted()</code>, or with <code>setMessage(text, 'error')</code>.":
      "<code>{ rows, totals }</code> بعد التحقق. وأجب بـ <code>markSaved()</code> أو <code>markPosted()</code>، أو بـ <code>setMessage(text, 'error')</code>.",
    '<code>{ errors, totals }</code> when an entry is refused; the cursor goes to the first problem.': '<code>{ errors, totals }</code> عند رفض القيد؛ وينتقل المؤشر إلى أول مشكلة.',
    '<code>{ rows, totals }</code> on every change; <code>{ index }</code> when the current row changes.': '<code>{ rows, totals }</code> عند كل تغيير؛ و<code>{ index }</code> عند تغيّر الصف الحالي.',
    'Read or change the rows. Blank rows are left out of <code>getRows()</code> and of the events.': 'قراءة الصفوف أو تغييرها. وتُستبعد الصفوف الفارغة من <code>getRows()</code> ومن الأحداث.',
    'Change the state of the grid.': 'تغيير حالة الشبكة.',
    'The checks for posting, the sums, whether there are unsaved changes, and the cursor.': 'تحقق الترحيل، والمجاميع، ووجود تغييرات غير محفوظة، والمؤشر.',
    'The same as the buttons; remove the grid.': 'مثل الأزرار تمامًا؛ وإزالة الشبكة.',
    'From <code>mudtail/journal-entry-grid</code>, with its styles inside. With MudTail Lite: <code>journalEntryGrid</code> from <code>mudtail/lite/journal-entry-grid</code> and the stylesheet <code>mudtail/lite/plugins/journal-entry-grid.css</code>.':
      'من <code>mudtail/journal-entry-grid</code> وأنماطها بداخلها. ومع MudTail Lite: ‏<code>journalEntryGrid</code> من <code>mudtail/lite/journal-entry-grid</code> وملف الأنماط <code>mudtail/lite/plugins/journal-entry-grid.css</code>.',
    '<code>--mud-journal-row-height</code> and <code>--mud-journal-unit</code> set the sizes; colours come from the palette.':
      'يحدد <code>--mud-journal-row-height</code> و<code>--mud-journal-unit</code> المقاسات؛ وتأتي الألوان من اللوحة.',
  },
};
