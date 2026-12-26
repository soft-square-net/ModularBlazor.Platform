---
title: Real Estate leads
description: "Visitors' enquiries about a listing: consent, minimal data, retention, assignment, who sees which lead, and mail to agents."
sidebar:
  label: Leads
  order: 5
---

A visitor's enquiry about a listing is a **lead**. It belongs to the agency (tenant) that owns the listing. Leads are
personal data, so the rules are strict. The module has been tested with substituted repositories and component tests;
**no real visitor, mail server or counsel's review of the consent text is behind it** (the text is a draft: have a lawyer
check it, for Egypt against Law 151 of 2020).

## Rules

- **Consent.** The server owns the consent text (Arabic and English, `GET /public/lead-consent?lang=`). The form shows it
  beside an **unticked** box, and `POST /public/leads` refuses without `consent: true`. The lead stores the exact text, the
  time and the language. The text mentions the retention time.
- **Minimal data.** Name, a phone number or an email (at least one), and an optional message. Phones accept Arabic digits. No IP
  address and no user agent are stored.
- **Never published.** Not in public pages, JSON-LD, sitemap or events. `realestate.lead-received.v1` carries ids only.
- **Spam guard, no third-party keys.** A honeypot field `website` (a bot that fills it gets a success-looking answer and nothing
  is stored) and a per-agency cap `RealEstate:LeadsPerHour` (default 60; over it the API says to try later). A listing not
  on the market answers 404.
- **Retention.** `RealEstate:LeadRetentionMonths` (default 24, 1 to 120) sets each lead's `expiresAt`. `LeadRetentionJob` deletes
  expired leads for every active tenant, 1000 a round, first about 3 minutes after start and then every
  `RealEstate:LeadPurgeIntervalHours` (default 6, 0 switches it off). `POST /leads/purge` and "Delete expired" stay.
- **Visitor's rights.** See: `GET /leads/{id}`. Erase: `DELETE /leads/{id}?version=` (gone for good). Export: `GET /leads/export`
  (CSV, UTF-8 with a byte order mark; cells starting with `= + - @` are neutralised against formula injection).

## Pages

- **Leads** (`/realestate/leads`): list with filters, an open lead (consent, dates, status, private note), two-step erase, copy
  of the CSV, "Delete expired", an "Assigned to" column and a filter (All, Mine, Unassigned), and on an open lead the user field
  with **Assign**, **Take it** and **Take it back**.
- **My leads** (`/realestate/my-leads`): the caller's own leads, without export, delete-expired, assignee filter, erase or assign.

## Assignment

`POST /leads/{id}/assign` `{ version, userId }` (`userId` null takes it back) needs `realestate.leads.assign`.
`POST /leads/{id}/take?version=` takes an unassigned lead for oneself and needs only `realestate.leads`; a lead somebody else
has is not taken from them. The assignee must be a member of the tenant (the platform's names directory is asked; if it does
not answer, the API says to try later). The lead stores only the user id, who assigned and when. A lead passed on to a
portal agency cannot be assigned. `GET /leads` and `/leads/export` take `assigned=me|none|{userId}`; the CSV has an
`assigned_user_id` column.

## Who sees which lead

See [Permissions](/modules/real-estate/permissions/): a tenant-wide grant sees all, a unit grant sees its unit and below, and
the owner (assignee, or the listing's agent while unassigned) sees their own. The lead keeps the unit path of its listing,
which follows `PUT /listings/{id}/unit` and `org.unit-moved.v1`; a one-off job fills the path of leads that came in earlier.
A lead of a listing with no unit belongs to the tenant.

## Mail to agents

Through the platform's mail module (members can turn it off in their mail preferences). `RealEstate:Notify:Leads` is `Off`,
`Assigned` (default) or `AssignedAndNew`. **Assigned** emails the assignee (kind `realestate.lead-assigned`), nothing for
unassigning, assigning to oneself or taking. **AssignedAndNew** also emails the listing's agent when an enquiry arrives (kind
`realestate.lead-new`), only for leads that stay with this site's own agent. Messages name the listing but never hold the
visitor's name, phone, email or message. `RealEstate:Notify:AppBaseUrl` (an absolute http(s) address) adds a button to
"My leads". A mail failure never refuses the change. Nothing is mailed to the visitor. Not tried with a real mail server.

## Passing a lead to a portal agency

Enquiries about a listing a portal got from an agency are forwarded to that agency and then erased here. See
[Import and portal](/modules/real-estate/import-and-portal/).
