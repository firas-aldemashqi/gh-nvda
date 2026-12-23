# Accessibility tree: the organizations

Two screens: `organizations.list` in the list region (region 3) and `organizations.detail` in the detail
region (region 4). Notation as in `uia-tree-shell.md`.

## The list

```
Group "المنطقة الرئيسية"                                    region 3
  Text "المنظمات"                                          heading level 1, Ar.Org.List.Title
  Edit "الحالة" (read-only, live polite)
  List "المنظمات"
    ListItem "منظمة sham-collective، مجموعة تبني أدوات عربية مفتوحة المصدر."
    ListItem "منظمة arabic-tools، أدوات صغيرة لمعالجة النص العربي."
    ListItem "منظمة nvda-addons، إضافات قارئ الشاشة NVDA."
  Button "عرض المزيد من المنظمات"                           visible only while a next page exists
```

- Tab order: list (0), load more (1), status (2). `Enter` on a row opens that organization in the detail
  region, and `Ctrl+R` reloads the list.
- The row's Name is `Org.List.Item.A11y`: the login, isolated, then what the organization wrote about
  itself, or `Org.NoDescription` when it wrote nothing.
- The entry records `org:<id>`, so `Alt+Left` returns to the same row.

## One organization

```
Group "تفاصيل العنصر"                                     region 4
  Text "منظمة sham-collective"                              heading level 1
  Edit "المنظمة" (read-only)
      الاسم: المجموعة الشامية
      الوصف: مجموعة تبني أدوات عربية مفتوحة المصدر...
      الموقع: https://sham-collective.example
      المكان: دمشق
      عدد المستودعات العامة: 12
      عدد الأعضاء العامّين: 7
      تاريخ الإنشاء: 27 حزيران 2024
      المنظمة موثّقة عند GitHub
  Button "فتح المنظمة على GitHub"
  Text "مستودعات المنظمة"                                   heading level 2
  List "مستودعات المنظمة"
    ListItem "مستودع sham-collective/sham-radio، عام، آخر تحديث ..."
  Button "عرض المزيد من المستودعات"
  Edit "الحالة" (read-only, live polite)
```

- Tab order: the facts (0), the GitHub action (1), the repository list (2), load more (3), status (4).
- A field GitHub did not send says `Org.Unknown` instead of leaving a blank that looks like an empty
  value, and the two counts are the ones the organization endpoint reports: the screen does not call a
  second endpoint to invent a member count.
- `Enter` on a repository row opens that repository's own screen.

## States the same screen shows

| State | What appears |
| --- | --- |
| Loading the list | status `Org.List.Loading` |
| Loaded | status `Org.List.Loaded` with the count; announced politely |
| More loaded | status `Org.List.LoadedMore` with the count added |
| No organizations | status two lines: `Org.List.Empty.Title` then `Org.List.Empty.Body` |
| A token without the scope | status `Org.List.Scope` then `ErrorText.Body`, announced politely |
| Loading one organization | facts pane `Org.Detail.Loading` |
| An organization this account cannot see | facts pane and status `Org.Detail.NotFound`, announced assertively |
| No repositories visible | status `Org.Detail.RepositoriesEmpty` |
| Demo session | status `App.Demo.SignedOut`, the list empty, the GitHub action disabled |

## What it reads

- `GET /user/orgs` for the list: `login`, `id`, `description`. It needs `read:org` or `user`, which the
  app already asks for; without them GitHub answers 403 and the screen says the scope is what is missing.
- `GET /orgs/{org}` for the facts: `login`, `name`, `description`, `blog`, `location`, `is_verified`,
  `public_repos`, `public_members`, `created_at`.
- `GET /orgs/{org}/repos?type=all` for the repositories, one page at a time.

## What to check on Windows with Accessibility Insights

1. The list exposes ControlType List with one Name per row built from the login and the description.
2. The facts pane is a read-only Edit whose Name is `Org.Detail.Title`, and it is announced politely.
3. The repository list's rows read the same sentence the repository list itself uses.
