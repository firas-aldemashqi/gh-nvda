# Accessibility tree: the wiki screen

What NVDA and TalkBack should see on `wiki.page`. Notation as in `uia-tree-shell.md`.

## The fact this screen is built on

GitHub has no API for wikis. A repository's wiki is a separate git repository
(`{owner}/{repo}.wiki.git`), and GitHub's REST and GraphQL APIs expose no endpoint for reading, listing or
managing its pages. That is GitHub's own statement on the subject, from a maintainer closing the request for
it in the GitHub MCP server:

> Wiki content is accessible through a repository's `.wiki.git` remote, but GitHub's REST and GraphQL APIs do
> not provide endpoints for reading, searching, or managing wiki pages.
> — https://github.com/github/github-mcp-server/issues/694, 6 August 2026

So this build does exactly one thing: it reads one page's Markdown over plain HTTPS, from the raw file GitHub
serves for a wiki page (`https://raw.githubusercontent.com/wiki/{owner}/{repo}/{page}.md`). It cannot list the
pages, because a listing exists only in the wiki's git tree, and it cannot edit one, because an edit is a git
push to that tree.

Both limits are on the screen, in Arabic, as sentences. There is no disabled edit button: a control that
cannot work is worse than a sentence that says why.

## `wiki.page` — one page of one repository's wiki (list region, region 3)

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "الويكي"                                           heading level 1, Wiki.Page.Title
  Text "مستودع octocat/hello-world"                       Wiki.Page.Repository
  Text "اسم الصفحة"                                       heading level 2
  Edit "اسم الصفحة" (single line, starts as Home)          Wiki.Page.Field, help Wiki.Page.FieldHint
  Button "افتح الصفحة"                                    Wiki.Page.Open
  Button "تحديث"
  Text "نص الصفحة"                                        heading level 2
  Edit "نص الصفحة" (read-only, the page's Markdown)
  Edit "عنوان الصفحة على GitHub" (read-only)               Wiki.Page.Address
  Edit "حدود شاشة الويكي" (read-only)
      يقرأ التطبيق صفحات الويكي ولا يعدّلها، …               Wiki.Page.ReadOnly
      تسأل هذه الشاشة عن اسم الصفحة لأن …                   Wiki.Page.HowTo
  Text "اضغط Enter داخل حقل الاسم لفتح الصفحة."
  Edit "الحالة" (read-only, live polite)
```

- Tab order: the page name (0), open (1), refresh (2), the page's text (3), the address (4), the two limits
  (5), the status line (6).
- The screen opens on `Home`, GitHub's own name for a wiki's first page. The reader types any other name in
  the field: the `.md` suffix and the dash form of a space are added, so «Getting started» and
  «Getting-started.md» reach the same file.
- Enter inside the field reads the page it names. Nothing on this screen writes anything.
- The address line carries the page's address on GitHub, in a form a reader can copy into a browser: that is
  where a page is edited, since the app cannot.
- A page larger than a million characters is not shown in part: the text field carries the sentence with the
  page's size and its address (`Wiki.Page.TooLarge`), because a page that stops early and says nothing is the
  worst outcome for a reader who cannot see that it stops.

## States the screen shows

| State | What appears |
| --- | --- |
| No repository chosen | status `Wiki.Page.NoRepository`, announced politely, controls disabled |
| Loading | status `Wiki.Page.Loading` |
| Loaded | status `Wiki.Page.Loaded` with the page's name; announced politely |
| Empty page | the text field says `Wiki.Page.Body.Empty` |
| Page not there, or no wiki at all | status `Wiki.Page.Error.NotFound`, asserted, no dialog. GitHub answers 404 for both cases, so the sentence names both |
| Empty name | status `Wiki.Page.Error.EmptyName`, asserted, focus returns to the field |
| Too large | the text field carries `Wiki.Page.TooLarge` with the size and the address |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Demo session | `Wiki.Page.Demo`; nothing is requested |
| Cancelled | status `Device.Cancelled` |

## What is not verified here

- No window was shown: there is no WPF on the machine this was written on, so no key was pressed and no
  announcement was heard.
- The raw wiki address is real and serves the page's Markdown, but it is not part of GitHub's documented API
  (github/docs#8530 records that the raw link is undocumented). It is the only read GitHub serves for a wiki,
  and it is what this build uses. A change to it on GitHub's side would turn this screen into a NotFound
  sentence rather than into wrong text.
- Nothing was tried against a live wiki from this machine, and a private repository's wiki was not read with a
  token: the token is attached the same way as everywhere else, and only the live host can confirm it is
  accepted there.
