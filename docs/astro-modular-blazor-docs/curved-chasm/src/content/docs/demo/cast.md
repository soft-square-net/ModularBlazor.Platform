---
title: "The cast"
description: "The fictional staff of Al-Fajr: names, roles, accounts and what they do in the demo."
sidebar:
  order: 4
---


They all sign in to organisation `alfajr`. `demo.ps1` makes the password on your machine and prints it at the start (it keeps
it in `.data/secrets.json`); it is never written to a repository.

| Name | Role | Account | What they do |
| --- | --- | --- | --- |
| Laila Al-Mansour (ليلى المنصور) | Tenant admin | `alfajr-admin@modular.local` | كل شيء: تضبط الهيكل والصلاحيات وتنتقل بين الأشخاص بـ «التصرف باسم». |
| Youssef Al-Haddad (يوسف الحداد) | Reporter | `reporter@modular.local` | يقترح القصص من الميدان. |
| Mona Al-Sharif (منى الشريف) | Planning moderator | `moderator@modular.local` | تعتمد المقترحات وتختار مسار العمل لكل خبر. |
| Wafa Karim (وفاء كريم) | Writer | `writer@modular.local` | تكتب المحتوى ويقفل المحتوى باسمها أثناء الكتابة. |
| Ehab Al-Sayed (إيهاب السيد) | Editor | `editor@modular.local` | يراجع في المسار التقليدي ويعتمد النشر. |
| Rana Aziz (رنا عزيز) | Reviewer | `reviewer@modular.local` | تجيب على مهام المراجعة في مسار القرارات. |
| Dina Farouk (دينا فاروق) | Desk head | `desk@modular.local` | تنشر أو تجدول أو تعيد الخبر بسبب. |
| Magdi Nasser (مجدي ناصر) | Section manager | `manager@modular.local` | يخطط الورديات ويحدد زمن المعالجة لقسمه. |
| Samir Nabil (سمير نبيل) | Sport desk head | `sportlead@modular.local` | يرى «الفجر الرياضي» فقط. |
| Hala Mansour (هالة منصور) | Content designer | `designer@modular.local` | تصمم تخطيط الخبر للجوال وAMP والتطبيق والمكتب. |
| Tarek Al-Gamal (طارق الجمال) | Ad manager | `ads@modular.local` | يدير الحملات ومساحات الإعلان وتقارير الأداء. |
| Nadine Roshdy (نادين رشدي) | Audience lead | `audience@modular.local` | تدير الاشتراكات والموافقات والتنبيهات العاجلة. |
| Maged Adel (ماجد عادل) | Member without rights | `member@modular.local` | للتحقق من أن من لا يملك صلاحية لا يرى شيئاً. |

(Their demo duties are written in Arabic in the console and in the Arabic docs.)

## The organisation and its two titles

- **Al-Fajr Media Group** → Editorial → Newsdesk → sections **Local**, **Economy** and **Sport**.
- Two presses in Content: **Al-Fajr** (local, economy) and **Al-Fajr Sport** (sport), each with its own processing time.
- Workflows: *Desk flow (classic)* for every press, *Post with decisions* for Al-Fajr, *Sport post with decisions* for Al-Fajr Sport.

## Travelling between people

Never sign out. As **Laila Al-Mansour** open *Act as*, pick the person and give a reason. An amber banner shows who you are
acting as and for how long (30 minutes); *Return to me* brings you back. Everything done is recorded as that person, acted
by Laila.

:::note
*Act as* lists only people who hold rights, so **Maged Adel** (no rights) is not offered: sign in as him in a private window
for the "sees nothing" checks.
:::
