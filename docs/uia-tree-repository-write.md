# Accessibility tree: writing a repository

What NVDA should see on the three screens this pass adds: `repositories.compose` (a new repository),
`repositories.settings` (description, visibility, topics) and `repositories.collaborators`. All three are
hosted in region 4. The reading screens are described in `uia-tree-repositories.md`; this file covers only
the writes.

## Where they open from

`repositories.list` gains one row of buttons under the list:

```
  Button "مستودع جديد"                                      Ar.Repo.Write.Action.New
  Button "تفريع المستودع"                                   Ar.Repo.Write.Action.Fork
  Button "إعدادات المستودع"                                 Ar.Repo.Write.Action.Settings
```

- Tab order: list (0), load more (1), owner profile (2), new (3), fork (4), settings (5), status (6).
- **New** is always enabled: it needs no selection. **Fork** and **settings** stay disabled until a row is
  selected, and say `Ar.Repo.Write.List.SelectFirst` if they are somehow reached without one.
- All three are disabled in a demo session, which has no token.
- Fork asks for a name first (`Ar.Repo.Write.Fork.NamePrompt`), and an empty answer means GitHub reuses the
  source name. It then asks `Ar.Repo.Write.Fork.Confirm`, sends, announces `Ar.Repo.Write.Fork.Created` and
  adds `Ar.Repo.Write.Fork.Pending`, because GitHub finishes a fork in the background and the code is not
  there the moment the reply arrives.

## A new repository

```
Group "تفاصيل العنصر"                                       region 4
  Text "مستودع جديد"                                        heading level 1
  Text "اسم المستودع"                                       heading level 2
  Edit "اسم المستودع"                                       Ar.Repo.Write.NewNameLabel
  Text "الوصف"                                              heading level 2
  Edit "الوصف" (multiline)                                  Ar.Repo.Detail.Description
  CheckBox "خاص، فلا يراه إلا من تمنحه صلاحية"                Ar.Repo.Write.New.Private
  Button "إنشاء المستودع"                                   Ar.Repo.Write.New.Create
  Text "املأ الحقول ثم اختر الزر…"                            hint, not a tab stop
  Edit "الحالة" (read-only, live polite)                     the status line
```

- Tab order: name (0), description (1), private (2), create (3), status (4).
- The name rule is stated before the button: `Ar.Repo.Write.New.NoName` for an empty name,
  `Ar.Repo.Write.NewNameInvalid` for a name GitHub would refuse, and focus goes back to the box either time.
- The question `Ar.Repo.Write.NewConfirmBody` names the repository, and `Ar.Repo.Write.NewConfirmPrivate` is
  added when the private box is ticked.
- After the create the repository list is opened again, so the new row is where a person looks for it.

## Settings

```
Group "تفاصيل العنصر"                                       region 4
  Text "إعدادات المستودع"                                   heading level 1
  Text "مستودع firas/qalam"
  Text "الوصف"                                              heading level 2
  Edit "الوصف" (multiline)                                  Ar.Repo.Detail.Description
  Text "الخصوصية"                                           heading level 2
  ComboBox "الخصوصية"                                       ListItem "عام" / ListItem "خاص"
  Text "المواضيع"                                           heading level 2
  List "المواضيع"                                           one row per topic
  Button "إضافة موضوع"                                      Ar.Repo.Write.Settings.TopicAdd
  Button "إزالة الموضوع"                                     Ar.Repo.Write.Settings.TopicRemove
  Button "حفظ الإعدادات"                                    Ar.Repo.Write.Settings.Save
  Button "إدارة المتعاونين"                                  Ar.Repo.Write.Settings.Collaborators
  Text "اكتب موضوعًا واحدًا في كل مرة ثم اختر إضافة"           hint
  Edit "المواضيع" (read-only, live polite)                   the topic line
  Edit "الحالة" (read-only, live polite)                     the status line
```

- Tab order: description (0), visibility (1), topics (2), add (3), remove (4), save (5), collaborators (6),
  topic line (7), status (8).
- Topics are edited in the form and written with the save button, because GitHub replaces the whole list in
  one call: a topic added on its own would be a second write the reader did not ask for. Add asks
  `Ar.Repo.Write.Settings.TopicPrompt`; a topic with a space says `Ar.Repo.Write.Settings.TopicInvalid`, and
  one already in the list says `Ar.Repo.Write.Settings.TopicDuplicate`.
- Saving with nothing changed says `Ar.Repo.Write.Settings.NoChanges` and sends nothing. Otherwise the
  question `Ar.Repo.Write.Settings.ConfirmBody` is asked, with `…ConfirmPublic` or `…ConfirmPrivate` added
  when the visibility changes, because that is the one change here other people notice.
- `Ar.Repo.Write.Settings.TopicsFailed` is the state where the topics request failed on its own: the form
  still saves the description and the visibility, and says which part is missing rather than showing an empty
  topic list as if the repository had none.

## Collaborators

```
Group "تفاصيل العنصر"                                       region 4
  Text "متعاونو المستودع"                                   heading level 1
  Text "مستودع firas/qalam"
  Text "صلاحية المتعاون"                                    heading level 2
  List "متعاونو المستودع"
    ListItem "متعاون firas، الصلاحية إدارة"
    ListItem "متعاون salma، الصلاحية كتابة"
  ComboBox "صلاحية المتعاون"                                five choices, weakest first
  Button "إضافة متعاون"                                     Ar.Repo.Write.Collab.AddButton
  Button "تغيير الصلاحية"                                    Ar.Repo.Write.Collab.ChangeButton
  Button "إزالة المتعاون"                                    Ar.Repo.Write.Collab.RemoveButton
  Text "اختر متعاونًا ثم غيّر صلاحيته أو أزله."
  Edit "الحالة" (read-only, live polite)
```

- Tab order: list (0), permission (1), add (2), change (3), remove (4), status (5).
- The permission choice sits between the list and the buttons because the buttons use it: add sends the
  chosen permission, change sends it for the selected row. Selecting a row moves the choice to what that
  account holds now.
- A permission GitHub reports as a role the app does not know reads `Ar.Repo.Write.Permission.Unknown`; the
  five it knows read قراءة، فرز، كتابة، صيانة، إدارة.
- Each change is its own confirmed write, and the list is re-read afterwards: a permission change answers
  204 with no body, so the list is the only proof it took.
- Add asks for the account (`Ar.Repo.Write.Collab.AddPrompt`) and then confirms with
  `Ar.Repo.Write.Collab.AddConfirm`, which says the invitation has to be accepted before the access is real.

## What to check on Windows with Accessibility Insights

1. The three buttons on the repository list are named, and fork and settings are disabled until a row is
   selected.
2. The new-repository form's tab order is 0..4 and its two refusals put focus back on the name box.
3. The settings form opens with the current description, the current visibility and the current topics, and
   saving with nothing changed sends no request.
4. Making a repository private or public asks a question that says which direction it goes.
5. Each collaborator row is one name that carries the account and the permission in Arabic, and the
   permission choice follows the selection.
6. Removing a collaborator asks once and names the repository.
