---
title: "Tutorial 2: a story from idea to publication"
description: "Follow one story through the platform: proposal, writing, review, checks and publication on the site."
sidebar:
  order: 8
---


**Time:** 20 minutes · **Level:** intermediate · **You will learn:** how the modules work together in one story's journey. Assumes [Tutorial 1](/demo/tutorial-1-first-run/) is done.

The idea: do not show modules one by one, **follow the story**. Sign in once as Laila and travel with Act as.

## Stop 1: the proposal (NewsRoom)

1. As Laila open `/newsroom/proposals`. Seeded proposals are there in their states.
2. Act as a **reporter** and open a new proposal: title, summary, section (Local).
3. Submit it. The **Elsa workflow** starts: it waits for the desk manager's decision and then assigns a writer (in the demo the wait is 5 seconds, not 5 minutes).

**Say:** "Nobody assigns the story by hand; the decision, the deadline and the accountability live in the workflow."

## Stop 2: decision and assignment (Elsa and Shifts)

1. Act as the desk manager and open the decisions inbox.
2. Note that only people on the current shift receive work: someone off duty is not assigned. (If the shift ended run `demo.ps1 shift`.)

## Stop 3: writing and locks (Content)

1. Act as the **assigned writer** and open the story in `/contents/posts`.
2. Edit the headline and body. The story's fields come from the **story type** in DynamicFields.
3. In a private window let another colleague open the same story: they see a **lock** in your name and cannot type over you.

## Stop 4: review and checks (SEO and approval)

1. Ask for review. The reviewer (an editor) sees the story and approves it or sends it back with a note.
2. On publish the **SEO checks** run: a missing description or image alt text blocks publication with a clear message. Fix both and publish.

## Stop 5: design and publication (Content Designer and Site)

1. Act as the **designer** and open the story in the studio: switch Mobile, Desktop, AMP and App.
2. Open `http://alfajr.localhost:5180/ar/`: the story appears on the public site; then find its title in **Search**.

:::note
Open the studio from the side menu instead of typing its address, or "could not load the module" may appear (see [Troubleshooting](/demo/troubleshooting/)).
:::

## What you proved to the customer

- One journey crossed **8 modules** with no copy and paste.
- Every step is in its owner's name and in the audit log.
- Nothing is published that skips the checks.

Next: [Tutorial 3](/demo/tutorial-3-act-as/).
