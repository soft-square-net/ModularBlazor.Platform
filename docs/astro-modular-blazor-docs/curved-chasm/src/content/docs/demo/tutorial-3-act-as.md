---
title: "Tutorial 3: travelling between people with Act as"
description: "Show the platform through every role without signing out or in."
sidebar:
  order: 9
---


**Time:** 5 minutes · **Level:** beginner · **You will learn:** to show the same screen with different rights, without signing out.

1. Sign in **once** as `alfajr-admin@modular.local` (Laila Al-Mansour, tenant admin).
2. Open *Act as* from the menu. The candidates appear (14 people in the demo).
3. Pick **Hala Mansour** (the designer) and write a short reason, such as "customer demo". An **amber banner** shows her name and the session length (30 minutes).
4. Notice what changed: the side menu shows only what Hala may use, and screens she has no right to refuse her.
5. Press *Return to me*. The banner disappears and your rights are back.
6. Try another person (the writer, then the reviewer) and compare the menus.

## Why not sign out and in?

- It saves a minute for every move in front of a customer.
- Everything you do is recorded in the person's name **acted by** Laila: the audit trail stays honest even in a demo.
- The session ends by itself after 30 minutes.

:::note
**Maged Adel** has no rights, so he is not among the candidates. To show "someone who sees nothing" sign in as him in a private window.
:::

## Trying it from the command line

The screen uses the Impersonation API: start a session and end it. We checked both with commands (201 on start, 204 on end); clicking the buttons with a mouse was not tested automatically.

Next: [Tutorial 4](/demo/tutorial-4-customize/).
