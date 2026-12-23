# Accessibility tree: writing a release

What NVDA should see on `releases.compose` (the release form, region 4) and what the release detail screen
adds for the three actions on a release. Notation as in `uia-tree-shell.md`. The reading screens are
described in `uia-tree-releases.md`; this file covers only the writes.

## The form

One screen does both jobs: `releases.compose` with no release id creates a release, and the same screen with
a release id edits one. The heading and the button are the only things that differ.

```
Group "تفاصيل العنصر"                                       region 4
  Text "إصدار جديد"                                         heading level 1, Ar.Release.Write.New.Title
  Text "مستودع octocat/hello-world"                         Ar.Release.List.Repository
  Text "الوسم"                                              heading level 2
  Edit "الوسم"                                              Ar.Release.Write.Tag.Label
  Text "اسم الإصدار"                                        heading level 2
  Edit "اسم الإصدار"                                        Ar.Release.Write.Name.Label
  Text "ملاحظات الإصدار"                                    heading level 2
  Edit "ملاحظات الإصدار" (multiline)                        Ar.Release.List.Notes.Title
  CheckBox "مسودة، فلا ينشره GitHub قبل أن تنشره أنت"        Ar.Release.Write.Draft
  CheckBox "إصدار غير نهائي، فلا يعرضه GitHub كأحدث إصدار"    Ar.Release.Write.Prerelease
  Button "إنشاء الإصدار"                                    Ar.Release.Write.Create
  Text "املأ الوسم ثم اختر زر الإنشاء…"                       hint, not a tab stop
  Edit "الحالة" (read-only, live polite)                     the status line, Ar.A11y.Landmark.Status
```

- Tab order: tag (0), name (1), notes (2), draft (3), pre-release (4), create (5), status (6).
- Editing opens the same screen with `Ar.Release.Write.Edit.Title`, the fields filled from the release, the
  tag box **read-only** (a tag is what other people's scripts point at), the help text on it saying
  `Ar.Release.Write.Tag.Fixed`, and the button reading `Ar.Release.Write.Save`.
- Nothing is sent by a keystroke inside a field: Enter in the notes box adds a line, and the button is the
  only writer. There is no screen-level shortcut that writes.

## What the reader hears

| Moment | What is spoken | Priority |
| --- | --- | --- |
| Opened | `Ar.Release.Write.Ready` | polite |
| Empty tag | `Ar.Release.Write.NoTag`, focus on the tag box | assertive |
| Tag with a space | `Ar.Release.Write.Tag.Invalid`, focus on the tag box | assertive |
| Nothing changed on an edit | `Ar.Release.Write.NoChanges` | polite |
| Created and published | `Ar.Release.Write.Created` with the name and the repository | assertive |
| Created as a draft | `Ar.Release.Write.CreatedDraft` — the word "مسودة" is the point | assertive |
| Edited | `Ar.Release.Write.Updated` | assertive |
| Failure | the Arabic sentence for the failure kind, assertively, with the dialog under it | assertive |
| Demo session | `Ar.Release.Write.Demo`, every field disabled | polite |

The question comes before the request, one line per fact: what will exist and in which repository, then
`Ar.Release.Write.CreateDraftNote` when the draft box is ticked, then `Ar.Release.Write.CreatePreNote` when
the pre-release box is. An edit asks `Ar.Release.Write.EditBody`, and adds `Ar.Release.Write.PublishNote`
when the draft box was ticked and is not any more, because that edit publishes the release to everyone
watching the repository.

After a create or an edit the release detail screen is opened on the tag, so the reader hears what GitHub
holds rather than what the form asked for.

## The three actions on a release

`releases.detail` gains one row of buttons under the download actions:

```
  Button "تعديل الإصدار"                                    Ar.Release.Write.EditButton
  Button "حذف الإصدار"                                      Ar.Release.Write.Delete
  Button "رفع ملف"                                          Ar.Release.Write.UploadButton
```

- Tab order after the download controls: edit (7), delete (8), upload (9).
- All three stay disabled until the release has loaded, and stay disabled in a demo session.
- **Edit** opens `releases.compose` with the release's id and its current name, notes and flags.
- **Delete** asks `Ar.Release.Write.DeleteBody` — which says the release goes and the tag stays — then
  deletes, announces `Ar.Release.Write.Deleted`, and opens the repository's release list, because the screen
  that was open describes something that no longer exists.
- **Upload** opens the system file picker, says the file name and its size in the question
  (`Ar.Release.Write.UploadBody`), then sends it. The progress bar and the sentence under it behave exactly
  as they do for a download: four milestones through the pane, the exact figure on the line below, the
  finished sentence `Ar.Release.Write.UploadFinished`, and a failure as `Ar.Release.Write.UploadFailed` plus
  the Arabic sentence for the kind, with the technical detail in the log only. Cancel says
  `Ar.Release.Write.UploadCancelled` once.
- A file the reader did not pick says `Ar.Release.Write.UploadNoFile` and sends nothing.

## What to check on Windows with Accessibility Insights

1. The form's tab order is 0..6 and every control has one name from the catalog.
2. Editing a release opens with its notes in the box, and the tag box refuses a change but can still be read
   and copied.
3. Creating a draft says "مسودة" in the sentence after it, not only on the row.
4. Deleting asks once, and the sentence says the tag stays.
5. During an upload, exactly four percentage announcements arrive, then one completion sentence naming the
   file; the file appears in the asset list without a second refresh.
6. Cancelling an upload says «أُلغي الرفع» once and opens no dialog.
