---
title: Real Estate configuration
description: "Every RealEstate setting, its default and where it is explained."
sidebar:
  label: Configuration
  order: 8
---

Settings are in the section `RealEstate`. The defaults below are in the module's manifest and are changed per host on the Host
Modules page. Import sources and `AllowedHosts` are read from the host's own configuration.

| Setting | Default | Meaning |
| --- | --- | --- |
| `RealEstate:MaxPageSize` | 100 | the largest page a list or search returns |
| `RealEstate:LeadRetentionMonths` | 24 | months before a lead is deleted (1 to 120) |
| `RealEstate:LeadsPerHour` | 60 | enquiries the public form accepts per hour for the agency; the rest are told to try later |
| `RealEstate:LeadForm` | false | show the enquiry form on a listing's page; also needs `Site:ModulePages:realestate:AcceptForms=true` in Site |
| `RealEstate:LeadPurgeIntervalHours` | 6 | how often expired leads are deleted (1 to 168; 0 switches the job off) |
| `RealEstate:LifecycleIntervalMinutes` | 15 | how often holds are released, expired listings ended and promotions ended (1 to 1440; 0 switches it off) |
| `RealEstate:ReviewRequired` | false | the only way to the market is review; set up the workflow first |
| `RealEstate:ResoRequestsPerMinute` | 120 | RESO requests a minute per client address, or per caller when sign-in is required; 0 turns it off |
| `RealEstate:ResoRequireSignIn` | false | the RESO routes need a caller with `realestate.reso` |
| `RealEstate:PrivacyUrl` | empty | the agency's privacy page, shown with the consent text |
| `RealEstate:Notify:Leads` | `Assigned` | `Off`, `Assigned` or `AssignedAndNew` |
| `RealEstate:Notify:AppBaseUrl` | empty | the client app address (absolute http or https) for the "My leads" button in mail |
| `RealEstate:Import:Sources:<name>` | none | importer sources; see [Import and portal](/modules/real-estate/import-and-portal/) |
| `RealEstate:Import:AllowedHosts` | empty | hosts a portal agency may be read from; empty means none |
| `RealEstate:Import:Pictures` | in code | `MaxFileBytes`, `PassBudgetBytes`, `ListingsPerPass`, `FetchTimeoutSeconds` for picture copies |

The manifest lists defaults for nine keys: `MaxPageSize`, `LeadRetentionMonths`, `LeadsPerHour`, `LeadForm`,
`LifecycleIntervalMinutes`, `LeadPurgeIntervalHours`, `ReviewRequired`, `ResoRequestsPerMinute` and `ResoRequireSignIn`.
`PrivacyUrl`, `Notify` and `Import` have their defaults in code only.

Also in the host: `Site:ModulePages:realestate` (enable the pages), `Workflows:Domains:realestate` and
`Elsa:Providers:realestate` for review (see [Listings](/modules/real-estate/listings/)), and `Access:DevGrants` for the
playground.
