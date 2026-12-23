# Accessibility tree: the project screens

What NVDA and TalkBack should see on `projects.list` and `projects.detail`. Notation as in
`uia-tree-shell.md`. Every sentence comes from the catalog; the key is named where it matters.

Both screens are read-only. Reading a project needs `read:project`, which the app requests; changing one
needs the wider `project` scope, which it does not, so no control here could succeed and none is offered.

## `projects.list` — the projects linked to one repository (list region, region 3)

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "المشاريع"                                         heading level 1, Project.List.Title
  Text "مستودع octocat/hello-world"                       Project.List.Repository
  Button "تحديث"
  Edit "الحالة" (read-only, live polite)
  List "المشاريع"
    ListItem "مشروع 3، خطة الإصدار 0.4، مفتوح، 6 عنصرًا، آخر تحديث …"
  Button "عرض المزيد من المشاريع"                          Project.List.More, only while a next page exists
  Text "يعرض هذا القسم المشاريع المرتبطة بهذا المستودع."     Project.List.Scope
```

- Tab order: refresh (0), the list (1), load more (2), the status line (4). The status line keeps the slot
  it has on the other lists, so a reader who arrows to it lands in the same place.
- The hint under the list says which projects these are. GitHub also has projects that belong to a person or
  an organisation and are not linked to any repository; this section is the repository's own Projects tab,
  and saying so keeps a short list from reading like a failed load.
- Enter on a row opens `projects.detail` in the detail region. The row's element id is the project's node id.

## `projects.detail` — one project and its items (detail region, region 4)

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "#3 خطة الإصدار 0.4"                               heading level 1
  Edit "المشروع" (read-only)
      الحالة: مفتوح
      عناصر المشروع: 6 عنصر
      الوصف: …
      حقول المشروع: الحالة، الأولوية، تاريخ الاستحقاق
  Button "تحديث"
  Text "عناصر المشروع"                                    heading level 2
  List "عناصر المشروع"
    ListItem "بلاغ 41: تصدير سجل الأخطاء إلى ملف · مفتوح · الحالة: قيد التنفيذ · الأولوية: عالية"
    ListItem "طلب دمج 58: إضافة شاشة النقاشات · مفتوح · الحالة: قيد المراجعة"
    ListItem "مسودة بلاغ: مراجعة كل الشاشات الجديدة مع NVDA · الحالة: لم تبدأ"
  Edit "عناصر المشروع" (read-only, the selected item one fact per line)
  Button "عرض المزيد من العناصر"
  Text "يقرأ هذا القسم المشروع وعناصره ولا يعدّلها، …"      Project.View.Items.ReadOnly
  Edit "الحالة" (read-only, live polite)
```

- Tab order: the metadata (0), refresh (1), the items list (2), the selected item (3), load more (4), the
  status line (5).
- An item's title line names what it is and then its own title: an issue and a pull request carry their
  number, a draft issue has none and says so by not printing one. An item GitHub hides from this account
  reads as `Project.Item.Kind.Redacted` and an item of a shape this build does not know reads as
  `Project.Item.Kind.Unknown`, never as an empty row.
- The metadata line carries the item's own state and then every field the project sets on it, as
  «name: value», one value per field. A field value of a kind this build does not read is left out rather
  than shown empty: half a value is worse than a value that is not there.
- The four field value kinds read are text, number, date and single select. A date is shown in the app's own
  date wording, not as GitHub's ISO string.
- Two reads, two failures: the project itself and its items are separate requests, so a project whose items
  fail still shows its title, its state and its description, and the status line says which of the two failed.

## States the two screens show

| State | What appears |
| --- | --- |
| No repository chosen (list) | status `Project.List.NoRepository`, announced politely, controls disabled |
| Loading | status `Project.List.Loading` or `Project.View.Loading` |
| Loaded | `Project.View.Loaded` for the project, then `Project.View.Items.Loaded` with the item count |
| No projects | status two lines: `Empty.Projects.Title` then `Empty.Projects.Body` |
| No items | status two lines: `Empty.ProjectItems.Title` then `Empty.ProjectItems.Body` |
| Project gone or not visible | status `Project.View.Error.NotFound`, asserted, no dialog |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Demo session | `Project.View.Demo`; nothing is requested |
| Cancelled | status `Device.Cancelled` |

## What is not verified here

No window was shown and no key was pressed: there is no WPF on the machine this was written on. The GraphQL
documents follow GitHub's documented Projects V2 schema and are driven in the tests through a stub transport;
nothing was tried against the live API. Two facts only the live service can settle: whether a given token's
`read:project` scope reaches a particular project, and how a project with a field kind this build does not
read (iteration, labels, users) looks once the unsupported values are left out.
