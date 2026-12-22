# NOTES — decisions this pass made, and what the next agent needs to know

Written by WP0 (the foundation pass). Everything here is a decision the study left open, a correction to
the study, or a fact the next agent would otherwise have to rediscover.

## 1. What exists now

```
GhNvda.sln
Directory.Build.props          shared compiler settings; warnings are errors in CI
build.cmd  run.cmd             Windows build and launch, ASCII only
Resources/strings.ar.json      the one Arabic catalog: 452 keys
Resources/glossary.ar.json     the fixed terms the catalog must use
src/GhNvda.Contracts/          frozen contracts: models, interfaces, navigation, log, formatting
src/GhNvda.Services/           platform and placeholder implementations
src/GhNvda.App/                WPF shell, five regions, sign-in, repository list, error log
src/GhNvda.App/Controls/       the accessible controls: read-only pane, progress, diff pane, confirm
src/GhNvda.Installer/          our own installer: install, shortcuts, uninstall entry, uninstall
src/GhNvda.Tests/              catalog, digits, redaction, log, navigation, diff, progress, installer tests
localization/                  the strings package: tool, tests, samples, docs (NOT in the solution)
tools/generate-ar.py           regenerates the Ar constants from the catalog
tools/capture-screenshots.ps1  the CI screenshot attempt
.github/workflows/build.yml    the build loop: restore, build -warnaserror, test, screenshots
contracts/CHANGES.md           the only way to change a frozen contract
docs/uia-tree-shell.md         the accessibility tree of the shell and the sign-in screen
```

Verified: `dotnet build GhNvda.sln -warnaserror` compiles with **0 warnings and 0 errors**, XAML and
the installer included, on the .NET 10 SDK. `dotnet test` runs: **48 passed, 0 failed**. The app itself
still has not been launched (see section 6).

## 2. Corrections to the study

1. **Five regions, four landmarks.** The strings package describes four F6 regions; the study fixes five
   (top bar, sidebar, list, detail, status bar). The user's decision list follows the study, so the app
   has five, and `A11y.Landmark.TopBar` was added to the catalog for the fifth.
2. **No Arabic-Indic digit setting.** The study offered a toggle; the user fixed Latin digits only, so
   there is no setting and `ArabicFormat.Culture` forces Latin digits everywhere.
3. **`net10.0-windows` without a Windows SDK version**, which keeps the build free of the Windows SDK
   projection package. The Windows 10 1809 floor is enforced at startup instead.
4. **"Not built yet" is an inline state, not a modal dialog.** A dialog on every list load would be
   noise. `GitHubErrorKind.NotImplemented` renders inline; real failures open the dialog and are
   announced assertively.

## 3. Decisions the study left open

- **Navigation titles are resolved text, not keys.** `NavigationEntry.Title` carries the Arabic string: a
  screen needs a name at construction time, and the app is Arabic only.
- **The resource convention is the strings package's, adopted as-is:** `Area.Element.Variant` keys, an
  `Ar` const class, `Strings.Get/Format`, no fallback, `ArabicFormat.Culture` for every format.
  Deviation, and why: the package generates `Ar` at build time by running a C# tool. This tree ships the
  generated `Ar.g.cs` and `ArKeys.g.cs` checked in, produced by `tools/generate-ar.py`, and
  `StringCatalogTests` fails if the catalog and the constants drift. Reason: the C# tool has never been
  compiled, and a build step that runs it would make every build depend on unverified code. Switch to it
  the day it compiles cleanly; the output shape is identical.
- **`Ar` lives in `GhNvda.Contracts.Localization`**, not `GhClient.Localization` as the package assumes.
  Its generator hardcodes the namespace, so it needs a parameter first.
- **Log messages are stored as keys plus arguments**, not finished sentences, so the reader renders them
  in today's wording. `LogMessages` holds the keys.
- **Logging is synchronous and locked**: one JSON line per entry, one file per day, seven days kept. A
  background queue would risk losing the entry that explains a crash.
- **The log screen is a sidebar section** (`Ctrl+L`), with refresh, copy details and clear.
- **Placeholder mode is one switch** (`GhNvda.Services.PlaceholderServices`). While it is on, the shell
  shows a permanent banner and offers a demo session; every placeholder call fails loudly and is logged.
  No fake GitHub data is ever shown.
- **One window.** Sign-in and shell are views inside `MainWindow`, so focus has one owner.
- **MVVM without bindings.** Hand-written XAML with code-behind: no converters, no templates, no styles,
  no bindings. That is the least fragile shape for hand-written XAML.
- **Token storage** is an in-memory store until WP1 replaces it with DPAPI. Nothing writes a token to disk.

## 4. For the next agents, in parallel

| Package | Can start now | Depends on |
| --- | --- | --- |
| WP1 auth | yes: `IAuthService`, `ITokenStore`, `AuthScopes.PersonalAccount` are frozen | nothing |
| WP2 API client | yes: `IGitHubClient` is frozen | WP1 for the token |
| WP3 repositories and issues | yes: `IRepositoryService` frozen; add your own service interfaces | WP2 |
| WP4 shell | yes, but the shell exists: extend it, do not rewrite it | nothing |
| WP5 controls | yes: `ReadOnlyTextPane` and `ErrorDialog` are the reference shape | nothing |
| WP6 screens | yes: copy `RepositoriesView`; add the id to `ScreenIds` and one case in `ScreenFactory` | WP3 |
| WP7 strings | yes: the catalog is the one file to edit; run `tools/generate-ar.py` after | nothing |
| WP8 packaging | later | WP0 |

Rules that did not change: do not edit `contracts/` without `contracts/CHANGES.md`; no Arabic text in
code, only in the catalog; no hand-drawn text; every control has a unique Arabic accessible name; every
read goes through ETag; every failure is logged.

## 5. The day the private repo becomes a public releases-only repo

Today the code lives in a private repository and the build loop is GitHub Actions on `windows-latest`.
When the app ships, the source repository stays private and a public repository carries releases only.
On that day:

1. Create the public repository (for example `gh-nvda-releases`) with a README and no source.
2. Move only release assets there: Velopack packages, the installer, the portable zip.
3. **The update URL moves.** Point the app at the new repository before that release ships: the update
   URL in WP8's Velopack configuration changes from the private repo to the public one. An installed app
   keeps looking where it was told, so the last release published from the private repo must carry the
   new URL and act as the bridge.
4. Keep the workflow in the private repo; the public one needs no CI beyond publishing assets.
5. If the private repo is deleted, its Actions history and artifacts go with it: download the screenshots
   and the last green test run first.
6. Do not publish the catalog, the glossary or the docs to the public repository. Releases only.

Nothing in the layout blocks this: `Resources/`, `src/` and `tools/` are self-contained, and WP8 will
read its publish settings from one file.

## 6. Not verified in this pass

- The app has never been run. It compiles, but no window has been shown, no key pressed, no announcement
  heard. The CI screenshot step is the first attempt at seeing it.
- NVDA behaviour is designed for, not observed. `docs/uia-tree-shell.md` says what the tree should be;
  WP9 must confirm it with Accessibility Insights on the real machine.
- The installer has never run. It compiles clean, and `InstallerPaths` (the path rules it enforces) has
  tests, but no file has been copied and no registry key written on a real machine. The first run must be
  on a disposable Windows install or a VM: it elevates and writes under `Program Files` and `HKLM`.
- The device-flow and API placeholders throw by design; nothing was tested against GitHub.

## 7. Why the test project does not target Windows

The app and the installer are `net10.0-windows`; the contracts, the services and the tests are plain
`net10.0`. That split exists because a `net10.0-windows` test project cannot run on a build agent that is
not Windows, and "the tests compile" is not a result. With the split, `dotnet test` executes here and
anywhere else: 48 tests, 0 failures, in under a second.

What moved to make that possible:

- `IScreen`, `AnnouncementRequest` and `IScreenFactory` left the contracts and now live in
  `src/GhNvda.App/Shell/IScreen.cs`, because they mention WPF types. The contracts stay free of any
  framework reference.
- `NavigationService` moved to `src/GhNvda.Services/Navigation/`, where it can be tested without a window.
- Anything a screen needs from a WPF-free layer is an interface in the contracts, not a control.

The rule for later packages: if a piece of logic can be tested with strings and numbers, it belongs in
`GhNvda.Contracts` or `GhNvda.Services`. A new type in `GhNvda.App` is only justified when it touches
WPF, and then it should be thin enough that the untested part is layout.

## 8. The installer

Our own, not Inno Setup, as the study decided. One project, `src/GhNvda.Installer`, four files worth
reading: `InstallEngine.cs` (the work), `App.xaml.cs` (install or uninstall from the arguments),
`MainWindow.xaml` (the Arabic window), `InstallerPaths.cs` in the services (the rules).

Decisions inside it:

- **Install directory:** `C:\Program Files\GhNvda`, fixed. The engine refuses any path that is not
  absolute, that is not Latin, or that sits directly at a drive root, and it says why in the window
  rather than failing silently. The study's constraint is that the install path is Latin; enforcing it in
  one place means no later screen has to remember it.
- **Elevation:** `requireAdministrator` in `app.manifest`. Elevation is allowed by the study, and a
  per-machine install needs it. The window opens already elevated, so the user sees the consent prompt
  before the app's own screen, not after a button press.
- **Shortcuts:** Start menu (all users) and desktop, made through `WScript.Shell` from the engine. No
  shell API interop, no COM registration.
- **Uninstall entry:** `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GhNvda` with
  DisplayName, DisplayVersion, InstallLocation, DisplayIcon, UninstallString, NoModify, NoRepair and
  EstimatedSize. That is what makes it appear in Settings, Apps. `UninstallString` runs the same exe with
  `--uninstall`, so there is one code path and one window for both directions.
- **User data:** never touched. `%LOCALAPPDATA%\GhNvda` holds the settings and the logs, and an
  uninstall leaves it alone. Someone who reinstalls keeps their account and their log.
- **Progress:** the copy reports 0 to 90 per cent, the shortcuts and the registry take the rest. The
  number is announced through the same policy the app uses for long operations, so an installer screen
  and an app screen behave the same way for a reader.
- **No updater here.** WP8's Velopack owns updates. The installer installs; it does not check for a
  newer version, and it should not grow that job.

## 9. One catalog rule that costs a build

The generated `Ar` class is one nested class per key segment, so a key cannot repeat its parent's name:
`Install.Install` produces a member with the same name as its enclosing type, which C# forbids. The
action keys are therefore `Install.Action.Install`, `Install.Action.Uninstall` and `Install.Action.Close`.
`tools/generate-ar.py` now refuses to generate a catalog that breaks the rule, so the mistake fails in
the generator with a sentence instead of in the compiler with CS0542.

Two more things about the catalog that are easy to get wrong: `Ar.X` is the *text*, not the key name, and
`Strings.Format(text, args)` formats text while `Strings.FormatKey(key, args)` looks a key up first. The
log reader mixes them up easily because it formats stored keys.

## 10. The controls a screen should use instead of the stock ones

`src/GhNvda.App/Controls/` holds the four pieces every later screen should reuse. They exist so that a
screen never has to solve an accessibility question twice, and so that a wrong control is visible in
review as an import.

- **`ReadOnlyTextPane`** — a read-only, focusable, wrap-on text field. Used for any block of text a
  reader must be able to enter, arrow through and copy: a comment, an issue body, a log entry. It never
  takes the caret away and it announces its own name.
- **`DiffPane`** — the only way a change is shown. It parses a unified diff through
  `DiffFormatter` and prints numbered lines with a `+`, `-`, `@` or space marker. No side-by-side table:
  columns force horizontal navigation on a reader.
- **`ProgressPane`** — a progress bar that stays out of the tab order plus the sentence that carries the
  number, announced at 25, 50, 75 and 100 per cent once each through `ProgressAnnouncementPolicy`. It
  also has a failure sentence, so a stopped operation cannot leave a bar frozen at 60 per cent.
- **`ConfirmDialog`** — a yes or no question whose text is a read-only field that takes focus, with the
  confirm and cancel buttons next in the tab order and Escape cancelling. The Windows message box is
  banned for the same reason: its text is not where a reader looks.

They are wired where the operation lives, not here: the device flow gets `ProgressPane` in the sign-in
work (WP1), and the download and refresh paths get it with the API client (WP2, WP3). The contracts
under them (`DiffFormatter`, `ProgressAnnouncementPolicy`) are already tested; the controls themselves
are layout plus those calls.


## 11. WP1 and WP2: sign-in and the API client

Landed: the real OAuth device flow, the DPAPI token store, the API client, the repository service and
an issue service. The placeholder switches are gone and the placeholder client, repository service,
issue service and in-memory token store are deleted. What is left of that era is
`PlaceholderAuthService`, which is the demo session the shell is inspected with (`--demo`).

### The one thing that used to have to be configured

**The OAuth app client id, now built in.** `GitHubAuthOptions.FromEnvironment()` reads
`GHNVDA_OAUTH_CLIENT_ID` when it holds a value and otherwise falls back to `DefaultClientId`, the GhNvda
OAuth app registered on the owner's account, so a first run needs no environment at all. The id is public:
it identifies the app, the device flow needs no client secret, and shipping it is what makes the app
usable out of the box. A build for a different app overrides it with the variable; a blank variable falls
back to the built-in id instead of failing with `Error.NotConfigured`, which is now reached only when a
build is deliberately made with an empty id. BUILD.md says how to sign in, and how to point a build at
another app.

### Decisions this pass made

- **Expiring tokens are handled, not ignored.** GitHub says newly registered OAuth apps only get
  expiring access tokens from 5 January 2027, so the app requests `offline_access`, keeps the refresh
  token in the same encrypted record, and `GitHubTokenSession` renews two minutes before expiry. A dead
  refresh token (`bad_refresh_token`) is deleted and surfaces as an auth failure, which asks for a
  sign-in instead of retrying something that cannot work.
- **The token store is one encrypted file per account** under `%LOCALAPPDATA%\GhNvda\credentials`, with
  the account id as the file name (sanitised: letters, digits, dash, underscore). Writes go through a
  temporary file and a move, so a crash cannot leave half a token. Nothing in the store logs anything.
- **DPAPI is called through crypt32 directly**, not a NuGet package: the device-flow tokens are
  protected with `CryptProtectData` at current-user scope plus a fixed entropy value, and
  `CRYPTPROTECT_UI_FORBIDDEN` keeps a locked profile from opening a dialog. This keeps the "no packages
  outside the test project" rule true.
- **Retries are the documented ones.** A GET and a GraphQL query may be retried (three attempts,
  `retry-after`, then the primary reset, then one second and two seconds of backoff). A REST write and
  a GraphQL mutation are never retried, because a repeated POST can create the same issue twice. A
  rate limit that clears later than thirty seconds is reported with its reset time instead of freezing
  the window: the app is for a screen-reader user who cannot see a spinner to know it is still working.
- **Reads are conditional.** Every REST GET keeps its ETag and asks with `If-None-Match`; a 304 answers
  from the cache and does not count against the primary limit. A write clears the cache.
- **The rate-limit snapshot comes from headers only** (`x-ratelimit-*`), never from a request of its
  own, so the status bar can never cost the user budget.
- **GraphQL errors are classified from `errors[].type` when it is present and from the message when it
  is not.** GitHub does not document the type values (github/docs#22607), so nothing pretends the set is
  known: an unrecognised error stays `Unknown` rather than being guessed into a friendlier kind.
- **`IIssueService` lives in Services, not Contracts**, because `IRepositoryService` is frozen and the
  issue screen is WP3's to grow. This pass implemented the one method the issue list needed then; WP3
  grew the interface to the two the screens need, and the merge moved the implementation to them.
- **A missing session is an auth failure, not an empty list.** `GitHubTokenSession` throws
  `GitHubErrorKind.Auth` when nobody is signed in, so a screen shows the Arabic sign-in sentence
  instead of "you have no repositories".
- **The composition root loads the settings file before the first window**, because
  `IAppSettings.LastAccountLogin` is what the session and `GetCurrentAsync` read.
- **The demo banner follows the session, not a placeholder switch.** `ShellView` shows
  `App.Demo.Banner` when the account is `PlaceholderAuthService.DemoLogin`, so the banner disappears for
  a real sign-in and the CI screenshot job keeps working.

### What is verified, and how

`dotnet test src/GhNvda.Tests` runs on any machine: Contracts and Services target plain `net10.0` and
the tests stub `HttpMessageHandler`, so nothing touches the network. 108 tests passed for this side
alone; the merged tree runs 185. The device flow, the polling interval, `slow_down`, `expired_token`,
`access_denied`, `device_flow_disabled`, the pasted token, the token store, the classification of every
status code, the retry rules, the ETag path, the repository mapping, the issue mapping and session
renewal are all covered.

**Not verified here:** the app has never been run (no Windows desktop runtime on this machine), DPAPI
itself has never executed (the store is tested with a stand-in protector, and the DPAPI protector is
compile-verified only), and nothing has been tried against the live GitHub API. The WPF build is
compile-verified with `-warnaserror` through `EnableWindowsTargeting`.

### The ConfirmDialog defect

`src/GhNvda.App/Controls/ConfirmDialog.cs` did `Strings.Get(Ar.Common.Cancel)`, which passes Arabic text
to the key lookup and throws `MissingStringException` the first time a confirm dialog opens (sign-out
uses one). It belonged to the controls package, so this pass reported it instead of fixing it. The merge
fixed it: `var cancelText = Ar.Common.Cancel;`, the text used directly. A search of the whole tree found
no second instance (section 13).

## 12. WP3 / WP6: the repository and issue screens

Built on r2. What is new, what it decides, and what a reviewer has to check on Windows.

**New in this pass**

- `src/GhNvda.Services/Issues/` — the issue domain: `IIssueService`, `IssueDetail`, `IssueComment`,
  `IssueQuery`, `IssueSort`, `IssueStateReason`, `IssueOperations`, `IssueText`.
- `src/GhNvda.Services/Paging/PagingState.cs` — the rows a paged list has loaded plus its cursor.
- `src/GhNvda.Services/Repositories/RepositoryText.cs` — the sentence a repository row is read as.
- `src/GhNvda.App/Screens/ScreenContext.cs` — what a screen is handed: the services it reads, the way to
  ask the shell to navigate, the way to record which row holds focus, and `IFocusTarget`.
- `src/GhNvda.App/Screens/Issues/` — the issue list and the issue detail, XAML and code-behind.
- `RepositoriesView` grew paging, virtualisation, Enter-to-open-issues, and focus restore.
- Shell: two screen ids, two factory cases, `NavigationService.RecordFocus`, a status bar that names the
  repository and the issue, and focus restore after a back or forward step.
- 16 tests in `IssueScreensTests` cover the row sentences, the metadata block, paging and focus restore.

**Decisions**

1. **The issue domain lives in `Services`, not in `Contracts`.** WP3 owns the domain services, and the
   frozen contracts carry no issue detail type. Nothing in `Contracts` changed shape; the only contract
   edits are two additive log operation ids and their two name entries, recorded in
   `contracts/CHANGES.md`.
2. **The detail screen shows only fields GitHub really reports and the catalog already had keys for:**
   state (with completed / not planned), author and creation time, last update, labels, assignees,
   milestone, description, and comments. Nothing was invented to fill a layout.
3. **The detail screen is read-only.** This wave opens no write on GitHub, so there is no close, comment
   or subscribe button. The catalog has keys for them; a later package that owns writes brings the
   buttons.
4. **Comment bodies are not list rows.** A comment row is its number, author and date; the body of the
   selected comment is a read-only pane. A 200-comment thread stays readable one comment at a time.
5. **Paging appends and never rebuilds.** `PagingState` is tested for that, because a rebuilt list is
   what makes a screen reader lose its place.
6. **Focus is recorded per entry, not per screen.** A screen reports `repo:<id>`, `issue:<number>` or
   `comment:<index>`; `NavigationService.RecordFocus` stores it on the current entry without raising
   `CurrentChanged`, so recording never reloads a screen. A back step therefore lands on the row the user
   left, and the shell announces `A11y.Announce.FocusRestored` once.
7. **A list screen stays alive behind a detail screen.** Coming back to the entry the user left does not
   rebuild the screen: the shell keeps it, so the loaded pages, the selection and the scroll position
   survive and only focus is restored. Rebuilding would drop a reader to the top of a freshly loaded
   first page, which is the exact loss this pass was asked to avoid.
8. **Text is built in the services layer.** `IssueText` and `RepositoryText` hold every sentence the two
   screens say, so the wording is testable without a window and the list, the detail and the
   announcements cannot drift apart.
9. **The screens read the real services.** While this side was built the issue service was still the
   placeholder, which fails loudly instead of showing a fake issue. The merge replaced it with
   `GitHubIssueService` over the real API client, so a signed-in account now opens its repositories,
   their issues and one issue with its comments. The `Error.NotImplemented` handling stays in both
   screens for a service that reports it.

**Not verified here**

- No window was shown, no key pressed, no announcement heard. The three new `docs/uia-tree-*.md` files are
  the specification to check with Accessibility Insights.
- `EnableWindowsTargeting` is how this pass compiled WPF on Linux: `dotnet build GhNvda.sln -warnaserror
  -p:EnableWindowsTargeting=true`. On Windows the flag is unnecessary.

## 13. The merge: one tree from WP1/WP2 and WP3/WP6

Both sides were rebased on the same r2 base, so the merge is additive. Every file both sides touched was
read on both sides and combined; none was overwritten.

**What had to be decided, file by file**

- **The catalog is the union, not a choice.** 460 keys on the WP1/WP2 side, 478 on the screens side, 452
  of them shared with no value that disagreed, so the merged catalog is 486 keys and `tools/generate-ar.py`
  regenerated `Ar.g.cs` and `ArKeys.g.cs` from it. Its own validator and the catalog tests are green.
- **`IIssueService` is the screens' shape, implemented by the API side's service.** WP3 needed
  `GetIssuesAsync(owner, name, IssueQuery, ct)` (state, sort, cursor) and `GetIssueAsync(...)`; WP1/WP2 had
  a narrower `GetIssuesAsync(owner, name, IssueState?, PagedRequest, ct)`. The merged interface is the
  screens', and `GitHubIssueService` implements it: the sort maps to GitHub's three documented order fields
  (`UPDATED_AT`, `CREATED_AT`, `COMMENTS`), and the detail query reads the issue with its labels,
  assignees, milestone and comments, following the comment cursor up to ten pages.
- **The composition root is WP1/WP2's real wiring plus the screens' `ScreenContext`.** One instance of
  the context, handed to the factory and to the shell, which fills in `Navigate` and `RecordFocus` when it
  exists. `ScreenFactory` is the screens' version because it builds all three screens.
- **`ShellView` is the screens' version** (issue parameters, focus restore, a status bar naming the
  repository and the issue) with the sign-in side's demo test: the banner follows the session
  (`PlaceholderAuthService.DemoLogin`), not a placeholder switch that no longer exists.
- **`PlaceholderServices` keeps only the demo session.** The placeholder client, repository service,
  issue service and in-memory token store are deleted, as the sign-in side deleted them.
- **The contracts take the sign-in side's additions** (`NotConfigured`, the refresh-token members,
  `offline_access`, the four API log ids) **and the screens side's two issue log ids**, so no side's
  contract change is lost. `IssueOperations` now points at the contracts' constants instead of repeating
  their strings, so one operation has one id.
- **The ConfirmDialog defect is fixed** at the source (`Ar.Common.Cancel` used as text). A sweep of the
  tree for the same mistake, passing a catalog constant to `Strings.Get`, found no other instance: the
  only other `Strings.Get` call takes a key, and the log reader uses `Strings.FormatKey` with the stored
  key, which is the correct pairing.
- **One key was renamed to keep the project's own validator green.** The screens side shipped
  `Common.Label.Value`, and `localization/tool/StringCatalog.Tool validate` rejects it with `GHSTR006`:
  a `Value` segment cannot become a C# member name in this catalog. The text is unchanged (`{0}: {1}`),
  nothing was dropped, and the five call sites in `IssueText` now use `Ar.Common.Label.Line`. The
  catalog is still 486 keys and the validator reports 0 errors.
- **Docs are both sides'.** `docs/uia-tree-shell.md` carries the screens side's section on the new
  screens, and `uia-tree-repositories.md`, `uia-tree-issues-list.md` and `uia-tree-issue-detail.md` are
  kept whole; `docs/api-endpoints.md` is the sign-in side's and is kept whole.

**Numbers from this tree**

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 185 passed, 0 failed, 0 skipped.
- Every test name from both sides is still present (108 and 64 respectively, 48 of them shared); the 8
  extra are new checks for the merged issue service: the detail mapping, the four sorts, the cursor, the
  second comment page, and an issue the account cannot see.

**What this tree does not prove**

- It has never run. No Windows desktop here, so the WPF app is compile-verified only, and the three UIA
  documents are unchecked against a real window and NVDA.
- DPAPI has never executed (the store is tested with a stand-in protector).
- Nothing has been tried against the live GitHub API; the API and issue tests stub the HTTP handler.
- The installer project compiles and its path logic is tested; it has not installed anything.

## 14. Direction: why the captured windows read backwards, and what now holds it

**The root cause.** WPF takes the paragraph base direction of every text run from the element's
`FlowDirection`, and the shaping, typography and number substitution from `FrameworkElement.Language`.
This tree set direction in exactly one place, a `FlowDirection="RightToLeft"` attribute on `MainWindow`,
and set neither the language nor the culture. So:

- every other surface (the screens' XAML roots, the panes and dialogs built in C#, the installer window)
  was right-to-left only if it inherited that one attribute, and nothing in the tree said so or checked it;
- the text engine ran under `en-US`, so the app formatted and shaped Arabic as if it were English;
- with a left-to-right base level, the bidi algorithm still draws an Arabic run right-to-left on its own,
  but it orders the *runs* of a mixed sentence left to right. Every sentence on these screens mixes in a
  repository name, a login, a number or a date, so the sentence reads with its parts reversed, which is
  what the screenshots showed. The same missing base direction puts the navigation on the left.

**Why nothing caught it.** `capture-screenshots.ps1` ended with `exit 0` whatever happened, the workflow
marked the step `continue-on-error: true`, and no step looked at the window's direction. A mirrored or
left-to-right capture was reported as a success, so the first person to notice was a person looking at
the PNG.

**What changed.**

1. `Bidi` (`src/GhNvda.Contracts/Localization/Bidi.cs`) is the one place that states the direction and the
   UI language, and the only place a bidi control character may be inserted. `Bidi.Isolate` wraps a Latin
   value (repository name, login, label, milestone, date, number) in U+2066 … U+2069 so its own order is
   fixed and the Arabic around it cannot reorder it; `Strip` and `HasControls` make that testable. Screen
   readers ignore the two characters.
2. `Rtl` (`src/GhNvda.App/Accessibility/Rtl.cs`) is applied once, at the very top of `OnStartup`, before
   any window exists: it sets `FrameworkElement.Language` to `ar-SY` for everything built in code, and the
   thread culture and UI culture to the app's Arabic culture with Latin digits. `Rtl.Apply(Window)` sets
   direction and language on a window the code creates, and both dialogs now go through it instead of
   carrying their own literal.
3. Every window and screen root declares it itself, so no surface depends on inheritance: `MainWindow`,
   `ShellView`, `SignInView`, `RepositoriesView`, `IssueListView`, `IssueDetailView`, `ErrorLogView`,
   `NotBuiltView`, and the installer's window all carry `FlowDirection="RightToLeft"` and
   `Language="ar-SY"`.
4. The text builders isolate the Latin values they insert: `RepositoryText.Describe`, `IssueText`
   (`DescribeRow`, `RepositoryLine`, `MetadataLines`, `DescribeComment`), the shell's status lines and the
   sign-in success line.
5. Every screen publishes the regions its report measures. `ILayoutRegions` (`src/GhNvda.App/Shell/LayoutRegions.cs`)
   is implemented by `ShellView` (five regions) and by `SignInView` (`SignInRegion`, its form, and
   `StatusRegion`, its status pane), so the report describes the screen that is actually on the window
   instead of finding nothing. `LayoutReport` asks the hosted screen first and falls back to the shell's
   named regions only for a screen that publishes none.
6. The capture step now proves the direction instead of assuming it. The app, started with
   `--layout-report <path>`, writes a small JSON naming the window's `FlowDirection`, its language, its
   culture, and each region's `FlowDirection` and pixel rectangle (`src/GhNvda.App/Shell/LayoutReport.cs`).
   `tools/capture-screenshots.ps1` photographs the sign-in window and the shell, and fails when a PNG is
   missing or under 4 KB, when the window or any region is not `RightToLeft`, when the language is not
   `ar-SY`, when a screen publishes fewer than two regions, when the sign-in report lacks its form or its
   status region, or when the navigation is not to the right of the list with the detail region left of it. The workflow step is no longer
   `continue-on-error`, and the artifact upload now fails when there is nothing to upload. The capture
   itself also calls `SetLayout(hdc, 0)` before `PrintWindow`: a right-to-left window photographed through
   a device context carrying the layout bit comes out mirrored, which is a false alarm that looks exactly
   like this defect.

**What the screenshots should now show.** The sign-in window with its title bar content and its fields
starting from the right: the heading and the intro at the right margin, the device-code field and its
buttons flowing right to left, the token field's label on its right, and the Arabic sentences reading in
order with the Latin values (`octocat`, `owner/name`, dates) in their own order inside them. The shell with
the navigation on the right edge, the list in the middle, the detail region on the left, the status bar
under them reading from the right, and the same sentence behaviour in every row and in the status lines.

**Test that pins it.** `src/GhNvda.Tests/DirectionTests.cs` (11 tests) reads the app's XAML and the three
sources that own a window, and fails if a window or screen root does not declare both attributes, if any
XAML asks for `LeftToRight`, if `Rtl.Apply()` is not called before `new MainWindow()`, if either dialog
stops going through `Rtl.Apply(window)`, if the catalog ever holds a bidi control character, or if a value
that crosses between Arabic and Latin stops being isolated. It caught this pass's own miss: `ShellView.xaml`
had no direction until the test was run.

**What is still unverified.** No window was rendered here: the proof above is the test plus the report the
app writes, and the pixels are only checked by the CI run on a Windows runner. The report and the
screenshot together are the evidence; either one alone is not.

## 15. Two defects the honest capture exposed

### The demo shell was not a session, and it said so with a dialog

The demo hook opens a local session named `demo` and hands it to the shell. The screens behind that shell
are the real ones, so the repository list asked `GitHubRepositoryService` for data, `GitHubTokenSession`
found no token and threw `GitHubErrorKind.Auth`, and `RepositoriesView` did what it does for any failure:
it put the error dialog on top of the shell. The screenshot therefore showed the shell with
«الرمز غير صالح» over it, and the dialog's technical field carried the English sentence from
`GitHubTokenSession.NoSession()`.

That is not a demo of the app: a session with no account is a state, not a failure. It is now explicit.
`ScreenContext.IsDemoSession` is set by the shell from the same test the banner uses, and
`RepositoriesView` answers it with `App.Demo.SignedOut` in Arabic ("وضع تجريبي: ما في حساب مسجّل...") and
makes no request at all, on load and on `Ctrl+R`. So the demo really lands on a signed-out shell: banner,
empty list with a reason, no dialog, nothing invented. The capture step photographs that state and the
layout report proves it is right-to-left.

### An English developer sentence reached the screen

The app is Arabic only, and the technical detail of a failure is English by nature: an exception message,
an HTTP reason phrase, a status code. Two paths printed it:

- `ErrorText.Body` interpolated `error.Detail` into the Arabic sentence for `Validation`, `RateLimit` and
  `Unknown`, so the sentence itself carried English;
- `ErrorDialog` showed `error.Detail` in its technical field, which NVDA reads out loud.

Both are closed. `ErrorText.Body` reads no part of the detail: `Validation` fills its template with
`Error.Detail.InLog`, `RateLimit` uses `Error.RateLimit.Wait` (the status bar already carries the reset
time), and `Unknown` uses `Error.Unknown.Plain`. The dialog's technical field says
`Error.Detail.InLog`: the detail is in the log, which is where a developer looks, and the log screen and
the log file are the only two places that read it. `GitHubError.Detail` now says so in its own
documentation, so the next person writing a screen does not reach for it.

**How it is enforced.** `src/GhNvda.Tests/DeveloperTextTests.cs` (5 tests) holds the line three ways:

1. every failure kind is built with a real English detail (`"Nobody is signed in on this machine."`) and
   the sentence builder must not let a word of it through;
2. every source file the app and the services ship is scanned, and a line that hands text to a
   user-visible sink (`SetReadableText`, `ShowStatus`, `Announce`, `new AnnouncementRequest`,
   `ErrorDialog.Show`, `.Text =`, `Title =`, `SetHelpText`, `SetName`) fails if it also names
   `error.Detail`, `error.Message`, `ReasonPhrase` or `StackTrace`. The log screen and the log store are
   the two whitelisted files;
3. every sentence `ErrorText` can produce must be catalog text: strip the numbers and it has to be a
   catalog value or a catalog template with its placeholders filled.

The scan is source-level on purpose: the app targets `net10.0-windows` and these tests run anywhere, so
reading the files is what lets a machine with no WPF enforce an Arabic-only screen.

**What is still unverified.** No window was shown here, so the demo shell and the dialog are proven by
their tests and by the scan, not by pixels; the CI run is what shows them. The scan proves that the sinks
it knows about receive no developer text; a new kind of sink would need adding to its list.

## 16. The installer: one package, two runtime paths, and an exact uninstall

The user settled this behaviour, and it is implemented as stated.

**One package, offline.** There is one installer project (`src/GhNvda.Installer`) and one payload folder
next to it, `payload/`: `payload/app/` is the framework-dependent app, `payload/runtime/` is the .NET 10
desktop runtime the installer carries. Nothing is downloaded at any point. The payload is built by the
release step and is not committed.

**The check.** `DotnetDesktopRuntime` reads the machine and nothing else: it looks for
`shared\Microsoft.WindowsDesktop.App\<version>` under `DOTNET_ROOT`, `%ProgramFiles%\dotnet`,
`%LOCALAPPDATA%\Microsoft\dotnet` and `%ProgramFiles(x86)%\dotnet`. A version is compatible when its
major is 10, because a `net10.0-windows` app does not roll forward across majors: 8 or 9 is
present-but-incompatible, not usable. The newest compatible version wins.

**The two paths.** `InstallPlanner` turns the answer into a plan and an Arabic sentence, and the window
says it before it copies anything:

- compatible runtime found → `RuntimeChoice.BorrowSystem`: only the app files are laid down, and the app
  runs on the machine's runtime from its own folder. Nothing about the runtime is copied, which is the
  disk space the user asked to save.
- absent or incompatible → `RuntimeChoice.CarryLocal`: the carried runtime is copied into the app's own
  folder next to the app, and `GhNvda.App.runtimeconfig.json` is rewritten to name
  `Microsoft.WindowsDesktop.App` as an *included* framework rather than one the machine owes, so the app
  runs from that folder. Nothing is registered, nothing machine-wide is created, and an existing runtime
  is not touched.
- needed but the package carries none → the install stops with `Install.Runtime.PayloadMissing` in Arabic
  rather than laying down an app that cannot start.

**The uninstall.** The install writes `install-manifest.json` in the app folder: the relative path of every
file it added, and whether it carried the runtime. Uninstall reads it and removes exactly those files, then
the folders that became empty, then the shortcuts and the uninstall entry. A borrowed runtime is not in the
manifest, so uninstalling cannot remove it. An install from before the manifest existed falls back to
removing the folder.

**Tests.** `src/GhNvda.Tests/InstallerRuntimeTests.cs` (13 tests): the compatibility rule (any 10.x yes, 9
and 11 no), newest compatible wins, the three plans and their catalog sentences, the borrow path adding no
runtime file, the carry path writing an `includedFrameworks` config with no `framework` reference, the
manifest round trip, and that a borrowed runtime cannot appear in a removal list. All of it runs on any
machine: the detection is pure over a version list, and the manifest is pure over strings.

## 17. One build, one version, and the updater we are not writing yet

- **One package only.** One installer project, one payload, one release asset. The two work packages' zips
  that were merged here are not release assets and must not be published; a release publishes the single
  installer. Anything older that carries the same name has to be deleted when it is replaced, so nobody
  downloads the wrong one.
- **One version.** The number lives in `Directory.Build.props` (`<Version>`), every project inherits it,
  and the installer writes its own stamped version into the uninstall entry, so a release and its entry
  cannot disagree. A test fails if any source file carries the number as a literal.
- **Stable asset name.** `GhNvda-Setup-<version>-win-x64.exe`, one asset per release, with the version in
  the name and nothing else in it. That is the name the future updater will look for.
- **What the updater will need, when the user has agreed a design.** A release the app can read without a
  token (the repository is private today, which is why this was deferred): a published release with that
  asset name, a `latest.json` or the release API carrying the version and the asset URL, the version
  compared against `InstallEngine.ProductVersion`, a download that verifies the file before running it, and
  a decision on whether the update replaces the app files in place or hands off to the installer. None of
  that is built here, and nothing in this tree closes the door on it: the version, the asset name and the
  install layout are the three things it needs, and all three are fixed.

## 18. One file: the payload lives inside the installer

The release asset is now a single executable, `GhNvda-Setup-<version>-win-x64.exe`: no zip, no folder, no
extraction step. Everything it installs is inside it.

**How it is put together.** `tools/make-release.ps1` publishes the framework-dependent app into
`payload/app`, copies the .NET 10 desktop runtime it carries into `payload/runtime`, zips the two into
`payload.zip`, and builds the installer with that zip embedded as `GhNvda.Installer.payload.zip`. A build
without the zip still compiles; the installer then says in Arabic that it carries no payload instead of
installing half an app.

**What happens when it runs.** `EmbeddedPayload.Open()` unpacks the payload into a folder it creates under
the user's own temporary directory (`GhNvda-Setup-<guid>`), the engine installs from that folder, and the
folder is deleted in a `finally`, so a failed or cancelled install cleans up as well. A developer's
`payload/` folder beside the exe still wins when it exists, which is how the installer is tested without
repacking.

**Why that extraction is safe.** The folder is created under `%TEMP%`, which Windows already restricts to
the signed-in user, with a fresh GUID in the name and never a fixed one, so there is nothing for another
process to pre-create or swap. Every entry is checked before it is written: a rooted path, a drive letter
or a `..` segment is refused rather than trusted, and the resolved path must still sit under the extraction
folder. A run that is killed leaves its folder behind; `PayloadExtractor.SweepLeftovers` deletes folders
that carry this installer's prefix and nothing else, and it runs before an install starts.

**What the single file costs.** Said plainly, because it is a real trade:

- **Antivirus reputation.** A fresh, unsigned installer that unpacks a runtime and writes an executable is
  a shape heuristics look at closely, and SmartScreen reputation is earned per file and per signature, so a
  new version starts close to zero again. Expect a warning on the first downloads until the binary builds
  reputation, or until it is code-signed. This is the main cost, and it is not something the code can fix.
- **Startup time.** The payload is extracted before the first file is installed: roughly the size of the
  payload, once, plus the temporary disk space to hold it until the install ends.
- **Temporary space.** About the size of the payload must be free under `%TEMP%` during the install. It is
  removed afterwards, and a leftover is swept on the next run.
- **Support.** The payload cannot be inspected without unpacking the exe, so a support case about the
  payload needs the release build's script rather than the shipped file.

The alternative that avoids all four is a zip or an MSI, which is exactly what the user did not want.

## 19. The runtime version in the config comes from the runtime, not from a constant

The defect, found by reading the installer before anyone installed it: on the carry path the installer wrote
a runtimeconfig naming `Microsoft.WindowsDesktop.App` **10.0.0** while the runtime it had just copied into
the app's folder was a specific patch version such as **10.0.16**. The host matches the name and version in
that file against the files in the folder, so on a machine with no .NET 10 the app could install and then
refuse to start with a version-not-found error. The worst kind of failure: the install reports success and
the app never opens.

**What it does now.**

- `RuntimePayload.ReadVersion(runtimeDirectory)` reads the version from the runtime being copied, never from
  a constant and never from the machine that happens to be installing. The authority is the runtime's own
  `Microsoft.WindowsDesktop.App.deps.json`, whose `libraries` entry names the framework and its version; the
  folder name is the fallback for a payload laid down straight from
  `shared\Microsoft.WindowsDesktop.App\<version>`. When neither yields a version the install stops with
  `Install.Runtime.UnreadableVersion` rather than writing a file it cannot match.
- `RuntimePayload.RewriteForRuntime(originalConfig, version, carry)` rewrites the app's **own** runtimeconfig
  instead of substituting a template: the target framework, the config properties and anything else the SDK
  wrote stay exactly as they are, and only the framework entry changes. `carry: true` turns the framework
  reference into `includedFrameworks` at the carried version; `carry: false` keeps it a framework reference
  at the version found on the machine, which is what the borrow path now writes.
- Both builders refuse a version that is not a real version (`Version.TryParse`, major above zero), so an
  empty or invented string cannot reach a file.

**The same class of mistake, elsewhere in the install path.** Checked and fixed:

- the runtimeconfig file name was a literal `GhNvda.App.runtimeconfig.json`; it is now derived from
  `InstallerPaths.ExecutableName`, so it follows the executable it belongs to;
- the borrowed path used to leave the app's original config untouched, which described a framework the
  machine might not have; it now writes the version it actually found;
- the carried path used to *replace* the SDK's runtimeconfig with a template that hard-coded `net10.0`; it
  now edits the real file, so the target framework and config properties come from the app;
- the uninstall entry's version comes from the assembly, which comes from `Directory.Build.props`, so there
  is no second copy of the number anywhere;
- the manifest lists the files the install actually wrote, not an assumed set, which is why the uninstall
  removes exactly those.

**Tests.** Five more in `InstallerRuntimeTests` (185 in the project now): the written config names the
version of the runtime that is actually carried; a config built from a constant would disagree and the test
fails; the borrow path names the runtime it borrows; a config with no real version is refused; the version
is read from the files and not from the folder name; an unreadable runtime is reported rather than guessed;
the app's own runtimeconfig is rewritten with its `tfm` and config properties intact; and a source scan
fails if any file ever hands a literal `"10.x"` to either config builder again.

**Version.** This ships as **0.2.1**, its own release, so the fixed installer is never mistaken for the one
that wrote the wrong version.

**What is still unverified.** No Windows here: the version is read from a real runtime folder only on a
machine that has one, and the app that starts (or does not) from the carried runtime is proven by the CI
machine the user installs on, not by this one. The reading logic itself is tested against the exact shape
the shared framework ships.
