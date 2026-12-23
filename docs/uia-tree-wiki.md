# Accessibility tree: the wiki screen

What NVDA and TalkBack should see on `wiki.page`. Notation as in `uia-tree-shell.md`. Every sentence comes
from the catalog; the key is named where it matters.

## The fact this screen is built on

GitHub has no API for wikis. A repository's wiki is a separate git repository
(`{owner}/{repo}.wiki.git`), and GitHub's REST and GraphQL APIs expose no endpoint for reading, listing or
managing its pages. That is GitHub's own statement on the subject, from a maintainer closing the request for
it in the GitHub MCP server:

> Wiki content is accessible through a repository's `.wiki.git` remote, but GitHub's REST and GraphQL APIs do
> not provide endpoints for reading, searching, or managing wiki pages.
> — https://github.com/github/github-mcp-server/issues/694, 6 August 2026

So the app carries a git client (LibGit2Sharp, with libgit2 inside the app) and works on that repository:
clone, change, commit, push, and read the result back from the remote. Listing the pages, which no HTTP
address can do, is reading the repository's tree. Nothing is asked of the reader: no git, no setup, no
administrator rights.

## `wiki.page` — one repository's wiki (list region, region 3)

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "الويكي"                                           heading level 1, Wiki.Page.Title
  Text "مستودع octocat/hello-world"                       Wiki.Page.Repository
  Text "صفحات الويكي"                                     heading level 2, Wiki.List.Title
  List "صفحات الويكي"                                     Wiki.List.Title
    ListItem "Home"                                       the page's own name, Latin and untranslated
    ListItem "Build"
    ListItem "Release notes"
  Button "افتح الصفحة"                                    Wiki.Page.Open
  Button "تحديث"                                          Common.Refresh, also Ctrl+R
  Button "أنشئ صفحة جديدة"                                Wiki.New, also Ctrl+N
  Button "عدّل الصفحة"                                    Wiki.Edit
  Button "احذف الصفحة"                                    Wiki.Delete
  Text "نص الصفحة"                                        heading level 2, Wiki.Page.Body.Title
  Edit "نص الصفحة" (read-only)                            the page's Markdown, whole
  Edit "عنوان الصفحة على GitHub: …" (read-only)           Wiki.Page.Address
  Text "اختر صفحة من القائمة لتُقرأ، واضغط Ctrl+R …"       Wiki.Page.Hint
  Edit "الحالة" (read-only, live polite)                  A11y.Landmark.Status
```

- Tab order is the reading order: the list (0), the five buttons (1-5), the page's text (6), the editor and
  its two buttons when it is open (7-9), the address (11), the status line (14).
- A page name is user data: `Home` and `Release notes` stay Latin in the list, never translated, and the
  list row's accessible name is the page's own name, not a record dump.
- Selecting a row reads that page from the wiki, and Enter on a row does the same. Both clone the repository
  once, so a slow network shows `Wiki.List.Loading` / `Wiki.Page.Loading` in the status line while it runs.
- The body is one read-only edit, never labels: NVDA reads it whole with one command and can select it.
  A page past a million characters is not shown in part; the sentence carries its size and its address.

## The editor (same screen, appears under the text)

```
  Text "نص الصفحة"                                        heading level 2, Wiki.Editor.Title
  Edit "اسم الصفحة الجديدة"                                Wiki.Editor.NamePrompt, only for a new page
  Edit "نص الصفحة"                                        Wiki.Editor.Title, the Markdown being written
  Button "احفظ الصفحة"                                    Wiki.Save
  Button "ألغِ التحرير"                                   Wiki.CancelEdit
```

- The editor is part of the screen and not a dialog: a dialog is a second window a reader has to find, and
  the editor belongs right after the text it replaces in the tab order.
- A new page asks for a name and a text in one place. A name Windows cannot store (a separator, `: * ? " < >
  |`) is refused with `Wiki.NameInvalid` and focus stays in the name field.
- A name that is already a page is refused with `Wiki.Exists` and the field is selected, so typing another
  name is one keystroke away. Nothing is overwritten.

## The three cases with no wiki, and the one action each

```
  Edit "…" (read-only)                                    the sentence for the case
  Button "أنشئ أول صفحة على GitHub"                        Wiki.Uninitialized.Action
```

| Case | Sentence | Action |
| --- | --- | --- |
| never initialised | `Wiki.Uninitialized.Body` | open `https://github.com/{owner}/{repo}/wiki` |
| switched off | `Wiki.Disabled.Body` | open the repository's settings |
| not visible to this account | `Wiki.NotVisible.Body` | open the repository |

- The case is decided by the repository's own `has_wiki`, read through the API client, because the clone's
  404 cannot tell the three apart. GitHub creates the `.wiki.git` repository the moment the first page is
  saved on the website, and never before.
- The action opens the reader's own browser. It is the only address this screen opens: everything else it
  reads and writes itself.

## What to check with Accessibility Insights

1. Every one of the nine buttons has a name and none of them is named by its content alone.
2. The list announces the page's own name, and arrowing through it does not read the address or the status.
3. A save announces `Wiki.Saved` politely; a refused save announces assertively and leaves the text in the
   editor.
4. The editor's name field is announced only while a new page is being written.
5. The "no wiki" sentence and its one button are reachable with Tab and read before the button.
