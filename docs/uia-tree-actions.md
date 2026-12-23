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

## `actions.run` — one run with its jobs and steps (detail region, region 4)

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
  Edit "الحالة" (read-only, live polite)
```

- Tab order: metadata (0), the job list (1), the steps (2), the status line (3).
- The steps of the selected job are read in a pane rather than a list, so a job with forty steps stays
  readable one line at a time; `Action.Run.Steps.Empty` says so when the job has none.
- Every job and step uses the same state vocabulary as the run itself, so «نجحت» means the same thing
  on all three levels.

## What to check on Windows with Accessibility Insights

1. The run list's rows read the five facts in order and the branch keeps its own order inside the
   Arabic sentence.
2. A run whose conclusion is `failure` reads «فشلت», never `failure`.
3. Enter on a row puts focus on the run screen's metadata block, not back on the list.
4. `Alt+Left` returns to the run list and lands on the same run row.
5. Selecting a job fills the steps pane and the pane is announced with its own name.
