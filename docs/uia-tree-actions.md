# Accessibility tree: the Actions screens

What NVDA should see on `actions.runs` and `actions.run`. Notation as in `uia-tree-shell.md`.

## `actions.runs` — the workflow runs of one repository (list region, region 3)

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "الإجراءات"                                        heading level 1, Ar.Action.List.Title
  Text "مستودع octocat/hello-world"                        Ar.Action.List.Repository, user data kept as is
  Button "تحديث"
  Edit "الحالة" (read-only, live polite)
  List "الإجراءات"
    ListItem "سير عمل CI، العملية 128، نجحت، الفرع main، بدأت في 22 كانون الأول 2026، 19:40"
    ListItem "سير عمل Release، العملية 7، قيد التنفيذ، الفرع release/1.0، بدأت في 22 كانون الأول 2026، 20:05"
  Button "عرض المزيد من العمليات"                          visible only while a next page exists
```

- Tab order: refresh (0), the list (1), load more (2), the status line (3).
- `HelpText` on the list: «اضغط Enter لفتح العملية».
- The row name carries five facts in one breath: the workflow, the run number, the state in words, the
  branch and the time it started. The workflow name, the branch and the numbers are GitHub's data and
  are isolated, never translated and never reversed.
- The state is never the raw token GitHub sent. Every status and conclusion maps to one Arabic phrase:

| GitHub sends | The row says |
| --- | --- |
| `queued` | في الانتظار |
| `in_progress` | قيد التنفيذ |
| `waiting` | بانتظار الموافقة |
| `requested` | في الطلب |
| `pending` | معلّقة |
| `completed` + `success` | نجحت |
| `completed` + `failure` | فشلت |
| `completed` + `cancelled` | أُلغيت |
| `completed` + `skipped` | لم تُنفَّذ |
| `completed` + `timed_out` | انتهت مهلتها |
| `completed` + `action_required` | تحتاج إجراءً |
| `completed` + `neutral` | اكتملت دون نتيجة |
| `completed` + `stale` | قديمة |
| `completed` + `startup_failure` | تعذر بدؤها |
| `completed`, no conclusion | اكتملت |
| anything else | بحالة غير معروفة |

## States the same screen shows

| State | What appears |
| --- | --- |
| No repository chosen | status `Action.List.NoRepository`; refresh disabled; announced politely |
| Loading | status `Action.List.Loading` |
| Loaded | status `Action.List.Loaded` with the count; announced politely |
| More loaded | status `Action.List.LoadedMore`; selection kept; rows appended, never rebuilt |
| No runs at all | status two lines: `Empty.Actions.Title` then `Empty.Actions.Body`; announced politely |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Demo session | status `App.Demo.SignedOut`; nothing is requested |
| Cancelled | status `Device.Cancelled` |

## `actions.run` — one run with its jobs, steps, log, artifacts and actions (detail region, region 4)

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "CI"                                               heading level 1, the workflow's name
  Text "العملية 128"                                       Ar.Action.Run.Number
  Edit "بيانات العملية" (read-only)
      العملية: نجحت
      سير العمل: CI
      الفرع: main
      الحدث: push
      المحاولة 2
      بدأت في 22 كانون الأول 2026، 19:40
      الإيداع 4f2a91c…
      انتهت في 22 كانون الأول 2026، 19:45
  Text "المهام"                                            heading level 2
  List "المهام"
    ListItem "مهمة build، نجحت"
    ListItem "مهمة deploy، في الانتظار"
  Text "الخطوات"                                           heading level 2
  Edit "الخطوات" (read-only)
      خطوة 1، Set up job، نجحت
      خطوة 2، Run tests، فشلت
  Text "سجل المهمة"                                        heading level 2
  Text "نطاق السجل"                                        the picker's label
  ComboBox "نطاق السجل"                                    «المهمة كاملة», then one entry per step
  Button "قراءة السجل"                                      HelpText: «اضغط Enter لقراءة السجل»
  Edit "سجل المهمة" (read-only)                             the log, one isolated line each
  Text "مخرجات العملية"                                    heading level 2
  Text "3 ملف"                                             Ar.Action.Artifact.Count
  List "مخرجات العملية"                                     HelpText: «اضغط Enter لتنزيل الملف المحدد»
    ListItem "ملف screenshots، الحجم 3 ميجابايت، ينتهي في 15 كانون الثاني 2027"
    ListItem "ملف logs-archive، الحجم 640 كيلوبايت، انتهت صلاحيته فلا يمكن تنزيله"
  Button "تنزيل الملف"
  Button "عرض المزيد من الملفات"                            visible only while a next page exists
  Button "إلغاء التنزيل"                                    visible only while a download runs
  Button "فتح مجلد التنزيل"                                 visible only after a finished download
  ProgressBar "شريط التقدّم"                                not a tab stop; milestones spoken at 25/50/75/100
  Edit (read-only)                                        the bytes so far, the saved path, or the failure
  Text "إجراءات العملية"                                    heading level 2
  Edit "إجراءات العملية" (read-only)
      يمكن إعادة تشغيل هذه العملية كاملة.
      يمكن إعادة تشغيل المهام الفاشلة وحدها، ومعها المهام التي تعتمد عليها.
      العملية انتهت، فلا يمكن إلغاؤها.
  Button "إعادة تشغيل العملية"                              visible only when GitHub would accept it
  Button "إعادة تشغيل المهام الفاشلة"                        visible only when there is a failed job
  Button "إلغاء العملية"                                    last in the tab order; visible only while the run is going
  Edit "الحالة" (read-only, live polite)
```

- Tab order: metadata (0), the job list (1), the steps (2), the log scope picker (3), read the log (4), the
  log pane (5), the artifact list (6), download (7), more artifacts (8), cancel the download (9), open the
  folder (10), what may be done (11), re-run (12), re-run failed jobs (13), cancel the run (14), the status
  line (15).
- The steps of the selected job are read in a pane rather than a list, so a job with forty steps stays
  readable one line at a time; `Action.Run.Steps.Empty` says so when the job has none.
- Every job and step uses the same state vocabulary as the run itself, so «نجحت» means the same thing
  on all three levels.

## The log

- The scope picker is rebuilt for the job the reader is on: «المهمة كاملة» first, then one entry per step,
  named «الخطوة 3: Run tests». Choosing another scope empties the pane, so a log left on screen can never
  be read as if it belonged to another step.
- Each line of the log is isolated with a Unicode left-to-right isolate before it reaches the pane. A log
  is GitHub's own Latin text inside a right-to-left window, and without that every line's punctuation
  moves to the wrong end. A line that already carries bidi controls is left exactly as it is.
- A log longer than 256 KB is cut there and the pane ends with `Action.Log.Truncated`: «السجل أطول من
  الحد الذي يقرأه التطبيق، فيُعرض أوله فقط.» A log that stops early without saying so is the one thing a
  reader who cannot see the window cannot catch.
- Nothing has been read yet: the pane is empty. The scope has no log: `Action.Log.Empty`. No job chosen:
  `Action.Log.NoJob`, said assertively, focus moved back to the job list. A failed read:
  `Action.Log.Failed` with the sentence for the failure, then the dialog.

## The artifacts

- One row per artifact: its name, its size and either the moment it expires or the fact that it has
  expired. An expired artifact is still a row, because GitHub still lists it, and the row says it cannot
  be downloaded instead of leaving the reader to find out from a failure.
- Enter on a row, or the download button, brings the zip down under `Downloads\GhNvda\<owner>-<repo>\`
  with the artifact's own name and `.zip`. The bar speaks at 25, 50, 75 and 100 per cent, the line under it
  carries the bytes, cancelling is one button away, and a finished download says the file name and the
  full path it was saved to.
- An expired artifact is refused in Arabic before any request is sent (`Action.Artifact.ExpiredRefused`);
  GitHub would answer 410 for it, and that answer is reported as «غير موجود» if it arrives anyway.
- More than one page of artifacts: «عرض المزيد من الملفات», rows appended, never rebuilt.

## The actions

The three actions are decided by `RunActionPlanner`, never offered blind, because GitHub refuses them:

| The run | Re-run the whole run | Re-run the failed jobs | Cancel |
| --- | --- | --- | --- |
| not finished (`queued`, `in_progress`, `waiting`, `requested`, `pending`) | not offered: `Action.Blocker.StillRunning` | not offered | offered |
| finished, nothing failed | offered | not offered: `Action.Blocker.NothingFailed` | not offered: `Action.Blocker.AlreadyFinished` |
| finished, a job ended `failure`, `timed_out`, `startup_failure`, `cancelled` or `action_required` | offered | offered | not offered: `Action.Blocker.AlreadyFinished` |

- `neutral` and `skipped` are not failures: a skipped job was skipped by the workflow's own condition, and
  running it again would skip it again.
- Each of the three asks a question that names the workflow, the run number and the branch before anything
  is sent: `Action.Confirm.ReRun.Question`, `Action.Confirm.ReRunFailed.Question`,
  `Action.Confirm.Cancel.Question`. None of them has a shortcut, and cancel is the last control on the
  screen.
- A request that was sent says so (`Action.ReRun.Requested`, `Action.ReRunFailed.Requested`,
  `Action.Cancel.Requested`) and the run is read again, so the attempt number and the state on screen are
  GitHub's, not a guess. A cancel GitHub refuses with 409 says `Action.Cancel.Refused` instead of a generic
  failure.
- A failed action says `Action.Command.Failed` with the sentence for the failure, announces it assertively,
  and opens the error dialog. Nothing on the screen is left reading as if the action had happened.

## States the run screen shows

| State | What appears |
| --- | --- |
| Loading | metadata, steps and log say `Action.Run.Loading` / empty; the actions pane says `Action.Command.Unavailable` and no action button exists |
| Loaded | `Action.Run.Loaded`, announced politely |
| Run not found | `Action.Run.Error.NotFound`, announced assertively |
| Service not implemented | `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| No artifacts | `Action.Artifact.Empty` in the artifact line; the list stays empty |
| Artifacts loaded | `Action.Artifact.Loaded` with the count, and `Action.Artifact.Count` under the heading |
| Demo session | `App.Demo.SignedOut` in the metadata pane; nothing is requested |
| Cancelled | `Device.Cancelled` |

## What to check on Windows with Accessibility Insights

1. The run list's rows read the five facts in order and the branch keeps its own order inside the
   Arabic sentence.
2. A run whose conclusion is `failure` reads «فشلت», never `failure`.
3. Enter on a row puts focus on the run screen's metadata block, not back on the list.
4. `Alt+Left` returns to the run list and lands on the same run row.
5. Selecting a job fills the steps pane, rebuilds the log scope picker and empties the log pane.
6. Reading the log of one step shows only that step's lines, and a line of Latin log text keeps its own
   order: the closing bracket of `##[endgroup]` stays at the end of the line.
7. A run with an expired artifact shows the expired row and refuses the download in Arabic, with no
   request sent.
8. A finished successful run shows «إعادة تشغيل العملية» and neither of the other two buttons, and the
   pane above them says why.
9. A running run shows only «إلغاء العملية», and pressing it asks a question that names the run before
   anything is sent.
