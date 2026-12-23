# The community pass: decisions, and what is not proven

This pass added four areas to the tree: discussions, projects, the wiki, and gists. It is written as a
section of `NOTES.md` that was kept in its own file so six passes merging at once cannot collide on the
same 95 KB document. If it belongs in `NOTES.md`, it is the section to paste there.

## What was built

```
src/GhNvda.Services/Discussions/     IDiscussionService, GitHubDiscussionService, models, text, operations
src/GhNvda.Services/Projects/        IProjectService, GitHubProjectService, models, text, operations
src/GhNvda.Services/Wiki/            IWikiService, GitHubWikiService, models, text, operations
src/GhNvda.Services/Gists/           IGistService, GitHubGistService, models, text, operations
src/GhNvda.Services/Sample/          SampleCommunityServices: the four sample services and their rows
src/GhNvda.App/Screens/Discussions/  the list, the thread, the new-discussion form, the parameters
src/GhNvda.App/Screens/Projects/     the list, one project with its items, the parameters
src/GhNvda.App/Screens/Wiki/         one wiki page, the parameter
src/GhNvda.App/Screens/Gists/        the list, one gist with its edit panel, the new-gist form, the parameters
docs/uia-tree-discussions.md         the tree NVDA should see, screen by screen
docs/uia-tree-projects.md
docs/uia-tree-wiki.md
docs/uia-tree-gists.md
src/GhNvda.Tests/                    DiscussionServiceTests, ProjectServiceTests, WikiServiceTests,
                                     GistServiceTests, CommunityScreenTests
```

Nine screens in all: three for discussions (list, thread, form), two for projects (list, items), one for the
wiki, and three for gists (list, detail with the edit panel inside it, form).

## Decisions that were not obvious

1. **GraphQL for discussions and projects, REST for gists, HTTPS for the wiki.** Discussions and Projects V2
   exist only in the GraphQL schema. Gists exist only in REST. The wiki exists in neither: it is a separate
   git repository, and GitHub serves a page's Markdown over plain HTTPS and nothing else.
2. **The wiki is read-only, and the screen says so.** GitHub has no API for wikis at all (see
   `docs/uia-tree-wiki.md` for the statement and its source), so an edit would be a git push to the wiki's own
   repository. This build does not carry a git client, and writing one to satisfy one screen would have been a
   subsystem larger than the rest of this pass. The screen reads a page, shows its address on GitHub, and
   carries two Arabic sentences that say it cannot edit and cannot list the pages. There is no disabled button:
   a control that cannot work is worse than a sentence that says why. This is the one part of the area that was
   asked for and is not delivered.
3. **The wiki service owns its HTTP client.** `IGitHubClient` sends every request to api.github.com, and a wiki
   page is not there. The service therefore carries its own client and the same token provider, exactly as
   `GitHubAssetDownloader` does, and classifies its failures through the app's one classifier.
4. **A discussion's thread is flattened in the service, not in the screen.** GitHub's thread is one level deep:
   a comment holds replies, and a reply names its parent. The service walks both and emits one reading order,
   skipping an id it has already added, so a reply GitHub reports twice cannot appear twice. A comment whose
   replies GitHub counted but did not return carries that count, and the row says how many are not shown.
5. **A project's field values are read in four kinds, and the rest are left out.** Text, number, date and single
   select are unambiguous. Iteration, labels, users and the rest would need their own sentences and their own
   rendering, and a value shown empty is worse than a value that is not there. A date is shown in the app's own
   date wording rather than as GitHub's ISO string.
6. **Projects are read-only.** Reading needs `read:project`, which the app requests; writing needs the wider
   `project` scope, which it does not. Adding that scope would widen the permission page every sign-in shows,
   for a screen this pass was not asked to make writable.
7. **The gist edit panel is inside the detail screen, and it sends only what changed.** A gist is one small
   object and its edit is two fields, so a screen of its own would have been two nearly identical XAML files.
   What matters is that the panel compares the description and the selected file's text against what it loaded
   and sends only the ones that differ: a description edit must not rewrite a file, and a file edit must not
   clear a description.
8. **A truncated gist file cannot be edited.** The API returns at most a megabyte of a file and says so per
   file. Writing back the part that came back would delete the rest of the file on GitHub, which is exactly the
   kind of silent damage a screen-reader user cannot catch.
9. **The new-gist form starts secret.** That is GitHub's own default, and publishing is the choice that cannot
   be taken back quietly.
10. **Four new sidebar sections, in GitHub's own order.** Discussions after pull requests, projects and the wiki
    after releases, and gists with the account's own things near the top. The section table is the only place
    the order lives, and shortcuts are found by screen id, so inserting four sections moves no shortcut.

## Shared files this pass edited, and how

Every one of these is additive: no existing line was reordered or rewritten.

| File | Change |
| --- | --- |
| `src/GhNvda.Contracts/Localization/LogOperationNames.cs` | twelve operation ids, and their names in the one switch; recorded in `contracts/CHANGES.md` |
| `contracts/CHANGES.md` | one row for those ids |
| `src/GhNvda.App/Shell/ScreenIds.cs` | nine screen ids |
| `src/GhNvda.App/Shell/ScreenFactory.cs` | nine cases and four usings |
| `src/GhNvda.App/Shell/ShellView.xaml.cs` | four usings, three parameter cases in `Navigate`, six in `ApplyParameter` |
| `src/GhNvda.App/Screens/ScreenContext.cs` | four constructor parameters, four properties, four usings |
| `src/GhNvda.App/Composition/AppServices.cs` | four service instances (each with its sample-session twin), four usings, one constructor call |
| `src/GhNvda.Services/Shell/ShellSections.cs` | four sections; the count in its comment |
| `Resources/strings.ar.json` | 239 keys, appended at the end |
| `src/GhNvda.Contracts/Localization/Generated/Ar.g.cs`, `ArKeys.g.cs` | regenerated by `tools/generate-ar.py`; 1533 keys |
| `src/GhNvda.Tests/ShellSectionsTests.cs` | the section count, 14 → 18, and the comment beside it |
| `tools/capture-screenshots.ps1` | four sections in the capture list, and the count in its comment |

## What is not proven

- **Nothing was compiled.** There is no .NET SDK on the machine this was written on, so no `dotnet build` and
  no `dotnet test` ran. The code was written against the tree's own patterns, and checked mechanically for the
  three things a blind pass gets wrong most often: every `Ar.` constant used exists in the regenerated
  `Ar.g.cs`, every `x:Name` a code-behind file touches exists in its XAML, and every XAML file parses. Braces
  and parentheses were balanced by a script over the stripped sources. That is not a build.
- **Nothing ran.** No window was shown, no key pressed, no announcement heard. The documents and bodies are
  GitHub's documented shapes and are driven in the tests through the stub transport.
- **No request reached GitHub.** No discussion was read or started, no project read, no wiki page fetched from a
  live host, no gist created or edited. The three write paths in particular have never been accepted by GitHub.
- **The wiki's raw address is undocumented.** It works today (checked against two public wikis while writing
  this) and it is the only read GitHub serves for a wiki, but it is not in GitHub's API documentation. If it
  changes, the screen shows a NotFound sentence rather than wrong text.
- **The new tests have never run.** They follow the existing suites' shape, and their expected values are the
  documents' own field names; a wrong assumption in one of them will show up as a red test rather than as a
  wrong screen, which is the right way round but still needs a machine with .NET 10 to find out.
