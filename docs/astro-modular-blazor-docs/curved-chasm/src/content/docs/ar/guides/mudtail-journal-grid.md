---
title: شبكة قيود اليومية
description: "شبكة مدين ودائن تعمل بلوحة المفاتيح لشاشات المحاسبة، كإضافة في MudTail وكمكون Blazor باسم MudTailJournalGrid."
sidebar:
  order: 20
---

إضافة `journal-entry-grid` (المجلد `src/MudTail/src/journal-entry-grid/`) كتلة إدخال لقيود اليومية على نمط النماذج
الجدولية في Oracle Forms: رمز الحساب، واسمه، والبيان، والمدين والدائن، مع علامة على السجل الحالي، وقائمة حسابات،
وفحوص لكل سطر، ومجاميع جارية، وفحص توازن قبل الترحيل. النصوص بالعربية والإنجليزية، وتعمل من اليمين إلى اليسار، وتقرأ
الأرقام العربية الهندية.

:::caution
فحوص الشبكة تساعد من يكتب فقط. **يجب على الخادم فحص القيد مرة أخرى.**
:::

## Blazor

يشحن `UI.MudTail` الإضافة ويحملها مع أول شبكة. والمكون في فضاء الأسماء
`soft.square.net.ModularBlazor.Abstractions.MudTail`.

```razor
<MudTailJournalGrid @ref="_grid" Accounts="_accounts" Rows="_lines" OnSave="SaveAsync" OnPost="PostAsync" />

@code {
    private MudTailJournalGrid _grid = default!;
    private IReadOnlyList<JournalAccount> _accounts = [new("1020", "Bank"), new("4000", "Sales revenue")];
    private IReadOnlyList<JournalLine> _lines =
        [new() { Account = "1020", Description = "Invoice 4471 paid", Debit = 1150m }];

    private async Task SaveAsync(JournalEntry entry)
    {
        await Ledger.SaveDraftAsync(entry.Rows);          // Ledger is your own service
        await _grid.MarkSavedAsync();
    }

    private async Task PostAsync(JournalEntry entry)
    {
        var problem = await Ledger.PostAsync(entry.Rows); // the server checks everything again
        if (problem is null) await _grid.MarkPostedAsync();   // read-only from here
        else await _grid.ShowMessageAsync(problem);
    }
}
```

| المعامل | المعنى |
| --- | --- |
| `Rows` | السطور (`Id` و`Account` و`AccountName` و`Description` و`Debit` و`Credit` و`Locked`)؛ المبالغ من النوع `decimal?` |
| `Accounts` | `JournalAccount(Code, Name)`. عند null يقبل أي رمز ولا توجد قائمة |
| `Decimals` (2) و`PageSize` (8) و`Posting` (true) | تقرأ عند إنشاء الشبكة |
| `ReadOnly` و`Label` | قيد للقراءة فقط، والاسم المقروء لقارئ الشاشة |
| `OnSave` و`OnPost` | يستلمان `JournalEntry` (أي `Rows` و`Totals`) |
| `OnChange` و`OnRefused` | عند كل ضغطة؛ وعند رفض الحفظ أو الترحيل |

- **التوابع:** `GetRowsAsync` و`SetRowsAsync` و`IsDirtyAsync` و`MarkSavedAsync` و`MarkPostedAsync`
  و`ShowMessageAsync(text, tone)` و`FocusRowAsync(index, field)`.
- إعادة العرض بالسطور نفسها تبقي ما كتب. أما قائمة `Rows` **بمحتوى آخر** فتحل محله.
- أثناء تنفيذ معالج الحفظ أو الترحيل يتجاهل أي حفظ أو ترحيل آخر.
- إذا كان `UI.MudTail` غائبا أو قديما يعرض المكون رسالة.

## JavaScript

```js
import { use, createComponent } from 'mudtail';
import journal from 'mudtail/journal-entry-grid';   // or loadPlugin('./mudtail.journal-entry-grid.js')

use(journal);
const grid = createComponent('journal-entry-grid', host, {
  accounts: [{ code: '1020', name: 'Bank' }, { code: '4000', name: 'Sales revenue' }],
  rows: [{ account: '1020', description: 'Invoice 4471 paid', debit: 1150 }],
  pageSize: 6,
}, {
  save: async ({ rows, totals }) => { await api.saveDraft(rows); grid.markSaved(); },
  post: async ({ rows, totals }) => { await api.post(rows); grid.markPosted(); },
  invalid: ({ errors, totals }) => console.log(errors),
});
```

الخيارات: `accounts` و`rows` و`decimals` (من 0 إلى 8، الافتراضي 2) و`pageSize` (من 1 إلى 100، الافتراضي 8)
و`readOnly` و`posting` (القيمة `false` تخفي زر الترحيل) و`label`. وتوابع أخرى: `getRows` و`setRows` و`addRow`
و`deleteRow` و`lockRow` و`setReadOnly` و`setAccounts` و`validate` و`totals` و`setMessage` و`dispose`. وأحداث أخرى:
`change` و`navigate`.

ومع MudTail Lite استخدم `journalEntryGrid` من `mudtail/lite/journal-entry-grid` وملف الأنماط
`mudtail/lite/plugins/journal-entry-grid.css`.
وتضمن [أداة التجميع](/ar/guides/mudtail-bootstrapper/) الشبكة بالمعرف `journal-entry-grid`.

## المفاتيح

| المفتاح | الإجراء |
| --- | --- |
| Tab وShift+Tab | الحقل التالي أو السابق |
| Enter والسهمان للأسفل والأعلى | الحقل نفسه في السطر التالي أو السابق؛ وEnter في آخر سطر يضيف سطرا |
| Page Up وPage Down وCtrl مع السهمين | كتلة سطور كاملة |
| Insert | سطر جديد تحت الحالي |
| Ctrl+Delete | حذف السطر الحالي (**لا تراجع**) |
| F9 وAlt+سهم للأسفل | قائمة الحسابات، مع بحث بالرمز أو الاسم |
| Ctrl+S | حفظ |

## القواعد

- للسطر مدين أو دائن، لا الاثنان. والمبلغ يحتاج إلى حساب موجود في القائمة.
- يقبل **الحفظ** قيدا غير متوازن بعد (مسودة). ويشترط **الترحيل** التوازن، ومبلغا في كل سطر.
- تجمع المبالغ بأصغر وحدة للعملة فتكون المجاميع دقيقة. والفاصل في غير موضعه مثل `1,5` بالإنجليزية خطأ.
- لا تفحص السطور الفارغة ولا تحسب ولا ترسل. وتبقى السطور المقفلة والقيود المخصصة للقراءة متاحة بلوحة المفاتيح.

وتعمل القواعد نفسها دون شبكة: `getPlugin('journal-entry-grid').validate(rows, { accounts })`، أو `validateEntry`
و`totals` المصدرتان من `mudtail/journal-entry-grid`.

## بنود المستند

الإضافة نفسها تبني بنود الفاتورة أو فاتورة المورد أو أمر الشراء أو حركة المخزون: `<MudTailLinesGrid>` في Blazor، أو
`createComponent('document-lines-grid', …)`. لها مفاتيح شبكة القيود نفسها (Tab وEnter وF9 وInsert وCtrl+S) وفحوصها
وحالتا السطر المقفل والقراءة فقط. أما الأعمدة فتحددها الصفحة: `Text` و`Code` (قائمة، F9) و`Number` و`Amount` و`Percent`
و`Total` المحسوب.

```razor
<MudTailLinesGrid Columns="_columns" Lists="_lists" Rows="_invoice.Lines" OnSave="SaveAsync" OnPost="PostAsync" />
```

- العمود الذي له `Role` يدخل في الحساب: الصافي = الكمية × السعر بعد الخصم، والضريبة = الصافي × `rate` لكود الضريبة،
  وكل منهما يُقرَّب إلى منازل العملة **لكل سطر**، فيطابق مجموع الأسطر إجمالي المستند. الحساب بأعداد صحيحة وليس double.
- القيم **نصوص** بنقطة عشرية (`"450.00"`)؛ اقرأ القيمة بـ `line.Decimal("price")`. الصافي والضريبة والإجمالي تأتي مع كل
  سطر، و`Totals` فيه مجاميع المستند.
- اختيار الصنف (بكتابة رمزه أو بـ F9) يملأ الأعمدة المذكورة في `Fill` إن كانت فارغة.
- حسابات الشبكة تساعد من يكتب فقط. **الخادم يعيد الحساب والفحص.**

## الحدود

- لم تختبر بقارئ شاشة حقيقي، ولم يقس التباين.
- لم يجرب جزء Lite ولا ملف الإضافة المبني في صفحة. وجرب مكون Blazor في تطبيق WebAssembly صغير، لا في تطبيق المضيف
  الكامل.

صفحة العرض هي **Components ▸ Plugins ▸ Journal Entry Grid** (نفذ `npm run dev` في `src/MudTail`).
