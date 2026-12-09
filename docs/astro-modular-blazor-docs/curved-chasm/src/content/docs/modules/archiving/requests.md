---
title: Access requests
description: How a publication asks for the original of a file it may see but not download, and the two decisions (the owner, then the central unit) that grant timed access.
sidebar:
  order: 60
---

Metadata and previews are visible to every linked publication that may see the file. **Originals** follow the licence: a
publication's own files and files marked *originals open* download at once; anything else is **asked for**.

```text
requester ─► request ─► owner publication decides ─► central unit decides ─► timed grant ─► download link
```

1. The requester (`archiving.browse`) gives a reason and optionally the days wanted.
2. The **owner** publication decides first on its **Access requests** page (`archiving.collection.manage`).
3. The **central unit** (`archiving.central.approve`) decides second. It can be turned off with `Archiving:RequireCentralApproval=false`.
4. An approval is a **timed grant** for the requesting publication: `Archiving:DefaultAccessDays` (30) unless the owner or the
   request names days, never more than `Archiving:MaxAccessDays` (365).
5. The requester then asks for a **download link**: a short-lived presigned link; each download is audited with the acting user.

A grant never widens who *sees* a file. It ends at once when the owner revokes it, the time ends, or the file is withdrawn.
Until it is granted, asking for the original answers "no such file".

The requester's publication gets a *My work* item the first time it reads a decision. There is no owner work item (the centre
cannot list another publication's approvers), so the owner's inbox is the page. A workflow (Elsa) can run the decision instead:
see the module README.

**Use in a post** copies a file into the publication's own Storage; if the centre later withdraws the source, the copy is flagged for
its owner and never deleted.
