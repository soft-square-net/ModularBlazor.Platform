---
title: Account and profile
description: The My account page (name, language, phone number, picture, password, two-step sign-in, signed-in devices), the sections modules add to it, and the Members page for tenant admins.
sidebar:
  order: 13
---

Every signed-in user has a **My account** page at `/account`, in the user menu. The Platform owns this profile: the
data is in the identity service, and no module such as [Organization](/modules/organization/) is needed for it.

## What a user can change

| On the page | Notes |
| --- | --- |
| Display name | The same in every tenant, unless a tenant has its own name for the user |
| Language | Saved on the account and applied at sign-in, in any browser |
| Picture | JPEG, PNG or WebP, at most 2 MB |
| Name used in this tenant | Empty means the account's name. A tenant admin can switch this off |
| Phone number | Per tenant, private unless the user shares it |
| Job title | Read only here; a tenant admin sets it |

- A new name shows elsewhere after the next token refresh, or after signing in again.
- A shared phone number appears in the administrators' member lists. No list for ordinary members shows it yet.
- A picture is cut to a square of at most 256 pixels and stored again as WebP, so none of the file's metadata is kept.
  It is never public: the user, and the active members of a tenant (for its joined members), fetch it with a token.
  It shows in the user menu and the user picker. An administrator cannot remove another member's picture.
- While [acting as another member](/modules/impersonation/) the page is read only, and a phone number the member does
  not share is hidden.

The page also links to the mail choices (`/mail/preferences`). The API behind it is `/api/account/me` on the identity
service; its routes are listed in the service's README.

## Password, two-step sign-in and devices

These are pages of the identity service, not of the app, so passwords never pass through the Blazor client. They use
the identity service's own sign-in, and *My account* does not link to them while acting as someone else.

| Page | What it does |
| --- | --- |
| `/Account/ChangePassword` | Asks for the current password. A wrong one counts towards the lockout. It does not revoke the apps' refresh tokens |
| `/Account/TwoFactor` | Sets up an authenticator app (QR code, then a code from the app) and shows 10 one-time recovery codes. Turning it on or off and making new codes ask for the password |
| `/Account/Sessions` | The user's own signed-in browsers across tenants: end one, or all the others |

With two-step sign-in on, a sign-in asks for a code or a recovery code after the password, and the tokens carry
`amr: mfa`. A set-password link does not sign such an account in. A tenant that requires MFA (`RequireMfa`) sends a
user without it to set it up.

A user who lost both the app and the recovery codes needs a platform admin:
`POST /api/service/platform/accounts/{userId}/reset-two-factor`. This is a service API call; the Platform's own admin
pages have no button for it.

Passkeys, security keys and "remember this browser" are not built. Two-step sign-in has not been tried with a real
phone authenticator.

## Sections added by modules

A module adds its own card to *My account* with one attribute; see
[Profile sections](/guides/layouts/#profile-sections). Organization adds **Job and units**
([Organization](/modules/organization/#menu-and-my-account)).

## Members: the tenant admin's page

A tenant admin gets a **Members** link (`/admin/members`, part of `Module.Admin`) and sees their own tenant only.
Platform admins reach it from **Administration** and can pick any tenant. On it an admin:

- invites, suspends, activates and removes members;
- sets a member's name and job title in the tenant;
- switches **Members may change their own names** off or on (on by default). With it off, a member can still change
  their account's name, and a tenant that was showing that name keeps the old one as its own.

Tenant roles are not in the access token, so the client asks the identity service whether the user is a tenant admin.
That only decides whether the link shows; the membership API checks every call.

## Upgrading an installation

- The identity service applies the `UserProfile` and `Avatars` database migrations. Existing tenants keep name
  self-editing on.
- `Module.Admin` now reaches every signed-in user, so tenant admins can open Members. Stored module settings are kept on
  upgrade: clear **Required role** and **Available to roles** of `Module.Admin` on the Client modules page. These upgrade
  steps have not been tried on an existing installation.
