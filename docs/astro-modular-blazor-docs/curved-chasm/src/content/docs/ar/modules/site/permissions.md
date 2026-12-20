---
title: صلاحيات وادوار ونطاقات Site
description: "وحدة Site لا تعلن صلاحيات وتخدم قراء مجهولين، وما تقراه من الوحدات الاخرى، والمنح الذي تعتمد عليه صفحاتها."
sidebar:
  label: الصلاحيات والادوار والنطاقات
---

:::note[المصدر]
قرئت من `ModularBlazor.Module.Site` فرع `main` (`29f3b4f`): `SiteModule.cs` و`PublicPage.cs` وREADME.
:::

## الصلاحيات

**لا توجد.** بيان Site لا يعلن صلاحيات ولا عميل خدمة. مسارها `GET`/`HEAD /api/site/web/{**path}` مجهول: القراء لا يسجلون
دخولا. والمستاجر يعرف من اسم المضيف او من ترويسة `X-Tenant`.

## ما تقراه وباي حق

تقرا Site البيانات المنشورة فقط عبر مسارات مجهولة، وترسل المستاجر في `X-Tenant`، دون رمز ولا كوكي.

| الوحدة | المسار | الحق |
| --- | --- | --- |
| Content | `/api/content/public` و`/public/{publicId}` و`/public/resolve` | مجهول |
| Content | `/api/content/public/lists/...` و`/public/kinds` | مجهول |
| ContentDesigner | `/api/contentdesigner/render/{publicId}` (و`/amp`) | مجهول، ويحتاج JSON-LD ان يملك **عميل الخدمة** في ContentDesigner الصلاحية `dynamicfields.read` في المستاجر |
| [Widgets](/ar/modules/widgets/) | `/api/widgets/public/page` | مجهول |
| [SiteTemplates](/ar/modules/site-templates/) | `/api/sitetemplates/public/page` | مجهول |

## الادوار

لا توجد. قراء الموقع العام مجهولون ولا يحتاج احد منحا لاستخدام Site. ويضبطها المديرون عبر اعدادات الوحدة
(`platform.modules.manage`).
