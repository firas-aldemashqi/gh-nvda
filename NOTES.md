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
alone; the merged tree runs 201. The device flow, the polling interval, `slow_down`, `expired_token`,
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
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 201 passed, 0 failed, 0 skipped.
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

## 20. The two packaging facts, now pinned

Two packaging mistakes were re-applied by hand twice, and both are silent: the release still builds, still
looks like a release, and simply does not work. This tree owns them from here on.

**1. The payload has to be embedded by full path.** A bare `Include="payload.zip"` resolves against the
project directory, so the archive at the repository root was never embedded and the installer shipped
carrying nothing. The project now embeds `$(MSBuildThisFileDirectory)..\..\payload.zip`, and a release
build (`-p:RequirePayload=true`) fails with an error when that file is missing, instead of producing an
installer that installs nothing.

**2. The installer has to be published, not built.** `dotnet build` produces a 160 KB apphost and leaves the
rest in a dll beside it, which is not a file that starts on a machine with no .NET. The release script
publishes the installer with `-r win-x64 --self-contained true`, `PublishSingleFile=true`,
`EnableCompressionInSingleFile=true` and `IncludeNativeLibrariesForSelfExtract=true`, and copies the result
to `dist\GhNvda-Setup-<version>-win-x64.exe`.

**The guard.** The script fails when the asset is under 40 MB, which is the check that caught both mistakes:
a release carries the app plus the desktop runtime, so a small file means the payload is not in it or the
build was not a publish.

**Pinned in tests.** `src/GhNvda.Tests/PackagingTests.cs` (5 tests) reads the project file and the release
script and fails if the payload stops being embedded by full path, if the release build stops requiring it,
if the publish stops being self-contained single-file with compression, if the 40 MB floor disappears, or if
the asset name stops being built from the one version.

**If a change of mine ever makes the release small again, the report says so.** The size is the symptom:
under 40 MB the payload or the runtime is missing, and that is a release that installs and then cannot
start.

**Version.** This ships as **0.2.2**.

## 21. Why v0.2.1 installed and would not start

The report was exact: the installer ran, the app never appeared, from the shortcut or from Explorer. This is
the investigation, in the order it was done, with what it found.

**1. What the app needs on disk at startup.** Enumerated, then checked against the payload and the manifest:

- `GhNvda.App.exe` (apphost), `GhNvda.App.dll`, `GhNvda.App.deps.json`,
  `GhNvda.App.runtimeconfig.json`, `GhNvda.Contracts.dll`, `GhNvda.Services.dll` — all in the
  framework-dependent publish, so all in `payload/app`;
- the Arabic catalog: **not a file at run time.** The strings are generated into
  `GhNvda.Contracts.Localization.ArKeys.Map` and `Strings.Get` reads that frozen dictionary; the app's
  project embeds no resource and reads no JSON. This was the first hypothesis and it is wrong: a missing
  catalog file cannot be the cause, because there is no catalog file.
- the .NET 10 desktop runtime and the host: **this is where it broke**, twice.

**2. The carried runtime was not a runtime.** The release script copied
`Microsoft.WindowsDesktop.App.Runtime.win-x64/<version>/` into `payload/runtime`, and the carry path laid
that down in the app folder. That pack holds the WPF framework only: it has no `Microsoft.NETCore.App`
(`coreclr.dll`, `System.Private.CoreLib.dll`) and no host (`hostfxr.dll`, `hostpolicy.dll`). An app laid
down from it cannot start on any machine, with or without .NET. It also had no runtimeconfig of its own,
which is why the installer wrote one from a version it believed.

**3. The borrow path could count a runtime the app cannot use.** Detection searched
`%LOCALAPPDATA%\Microsoft\dotnet` as well as Program Files. A per-user .NET is real, but the apphost of a
framework-dependent app does not resolve it unless `DOTNET_ROOT` is set, so an install could borrow a
runtime it can never find and the app would refuse to start. Detection now looks only where the apphost
looks: `DOTNET_ROOT`, `%ProgramFiles%\dotnet`, `%ProgramFiles(x86)%\dotnet`.

**4. The uninstall entry pointed at a file that was not there.** It names
`<install folder>\GhNvda.Installer.exe`, and the single-file release carries no separate installer, so
uninstall from Settings did nothing. The installer now copies itself into the folder and records it in the
manifest, so uninstall works and removes it.

**What changed.**

- `payload/runtime` is now a **self-contained publish of the same app**: both shared frameworks, the host,
  and a runtimeconfig the SDK wrote from those exact files. The carry path lays it down as it is and does not
  rewrite its config; the fallback that writes one (only for a payload without a config) still takes the
  version from the runtime that is actually there.
- Detection searches only the roots the apphost resolves, and the rule is pinned by a test.
- The startup path can no longer die silently: `StartupDiagnostics.WriteMarker` is the **first statement** of
  `OnStartup`, another marker follows each stage, and a failure anywhere is written to
  `%LOCALAPPDATA%\GhNvda\logs\startup-failure.txt` and shown as an Arabic dialog that names the file. The
  dispatcher and AppDomain handlers are wired too, so a crash after the window opens is also recorded.
- `--diagnose` writes `%LOCALAPPDATA%\GhNvda\logs\diagnostics.txt` and exits without opening a window: the
  application folder, which files are present or MISSING, the runtimeconfig it will run on, `DOTNET_ROOT`,
  the Windows build, the desktop runtimes found, and a verdict. That is the build to send when the window
  does not appear.

**Tests.** 198 in the project, 8 new: the marker records a stage, a failure is written with its stage and
environment, the diagnostic report states what is present and missing and what was found, the marker is the
first statement of startup and every failure path ends in a file plus an Arabic sentence, detection never
counts a user-local runtime, the carried runtime comes from a self-contained publish, and the uninstall entry
points at an installer that is actually in the folder.

**What is still unverified.** No Windows here, so the two install paths are proven by the payload's shape and
by tests, not by running an install. The next run on the user's machine settles it, and if it still fails the
`--diagnose` report and the marker file say exactly where.

**Version.** This ships as **0.2.3**.

## 22. The cause, with his machine's evidence

His machine has Microsoft.WindowsDesktop.App 5.0.17, 8.0.34 and **10.0.16**, so the install took the borrow
path, and the folder holds ten files: the app, its dlls and pdbs, the deps file, the runtimeconfig, and the
manifest. That list is complete, and here is why.

**The catalog is not a file at run time.** The strings are compiled into the app: `tools/generate-ar.py`
writes `ArKeys.Map`, a frozen dictionary of key to Arabic text, and `Strings.Get` reads that dictionary.
`GhNvda.App` embeds no resource and reads no JSON; the only mentions of `Resources/strings.ar.json` in the
shipped code are in generated file headers and one exception message. The publish output contains no catalog
file because none is needed, and the ten-file listing is exactly a framework-dependent install. The first
hypothesis was wrong, and this is the evidence that settles it.

**The runtimeconfig the borrow path wrote is the defect.** A WPF app on .NET 10 does not publish a single
`framework`. It publishes `frameworks`, an array of two entries:

```
"frameworks": [
  { "name": "Microsoft.NETCore.App",        "version": "10.0.0" },
  { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.0" }
]
```

The rewrite in v0.2.1 read neither shape: it set `options["framework"]` to a single desktop entry and left
the published `frameworks` array untouched. A runtimeconfig with both `framework` and `frameworks` is one the
host refuses outright, and a WinExe that exits before its first window shows nothing at all. That is the
whole symptom: install succeeded, runtime present and compatible, app never appears.

**What it does now.** `RuntimePayload.RewriteForRuntime` reads the shape it finds, through
`FrameworkEntries`, which understands `frameworks`, `includedFrameworks` and a single `framework`. It rebuilds
the entries with only the `Microsoft.WindowsDesktop.App` version replaced, keeps `Microsoft.NETCore.App` and
everything else exactly as published, and writes **exactly one** of the three keys, so the file can never
carry two. Borrow keeps the array at the version found on the machine (10.0.16); carry turns the same entries
into `includedFrameworks`; a single-framework config stays single.

**Tests.** Three new ones use the real published shape: the borrowed config keeps the two-entry array, changes
only the desktop version, has no singular `framework`, and keeps `tfm` and the config properties; the carried
config turns the whole array into `includedFrameworks` with both entries; a single-framework config keeps its
shape. 201 tests now, all passing.

**What he should see now.** With 10.0.16 on the machine the install takes the borrow path, writes a
runtimeconfig naming `Microsoft.WindowsDesktop.App` 10.0.16 inside the `frameworks` array, copies no runtime,
and the app starts. If it ever does not, `--diagnose` and `startup-marker.txt` say where it stopped.

**Version.** This ships as **0.2.4**. Anyone holding 0.2.1, 0.2.2 or 0.2.3 should install this over it: the
older installs are the ones with a runtimeconfig the host refuses.

## 23. The config is checked before it is written, not after the app fails to start

His installed file, read off his machine, is the proof:

```
"frameworks": [ { "Microsoft.NETCore.App", "10.0.0" }, { "Microsoft.WindowsDesktop.App", "10.0.0" } ],
"framework":  { "Microsoft.WindowsDesktop.App", "10.0.16" }
```

Two descriptions of the same thing in one file. The host accepts exactly one, refuses the file, and a WinExe
that is refused exits before its first window: nothing appears, no message, nothing to click. §22 covers why
v0.2.1 wrote it. This section covers what now stops it happening again, whatever a future change believes.

**The check.** `RuntimePayload.Check` reads a runtimeconfig the way the host does and answers with a pass or
with the catalog key of the Arabic sentence that says why it fails. It requires exactly one of `framework`,
`frameworks` and `includedFrameworks`; every entry to carry a name and a real version; exactly one entry
naming `Microsoft.WindowsDesktop.App`; that entry to name the version being described; and, when it is given
the frameworks actually installed on the machine, every entry to be satisfiable by one of them. Satisfiable
means the same major and minor and at least the requested patch, which is what the host's default
roll-forward does. `DotnetDesktopRuntime.InstalledFrameworkVersions` reads those from the `shared` folders
under the dotnet roots the app's own host looks in, so the check compares the file with the machine and not
with the file's own intentions.

**Where it runs.** `InstallEngine.PrepareRuntimeConfig` builds the file and checks it before a single file is
copied into Program Files. A file that fails throws its catalog key, and the window shows the sentence in
Arabic: no half install, no install that will not start. There is one write of the runtimeconfig in the
engine, and it writes only the text that was checked.

- Borrowing: the app's published config is the base, the desktop entry is set to the version found on the
  machine, and exactly one shape is left. The `Microsoft.NETCore.App` entry keeps the version the SDK
  published (10.0.0), because roll-forward inside 10.0 satisfies it from 10.0.16 and pinning it to a patch
  this code only guessed at would be the same defect in the other direction.
- Carrying: the self-contained publish's own config is kept, because the SDK wrote it from the files in the
  same folder. It is checked too, against the major version read out of the carried runtime.

**Tests.** Eight new ones, 209 in total, all passing. They include his file verbatim (two descriptions, both
keys) and require it to be refused with `Install.Runtime.ConfigBothShapes`; the borrow path on a machine with
10.0.16, requiring a file that names 10.0.16 in one shape and passes the check; a file naming a patch the
machine does not have, refused as unavailable; a file naming no desktop framework, and files that are not
runtimeconfigs, refused as unreadable; a file naming another version than the one described; the carried file
passing the same check and being refused for another major; every shape in and exactly one shape out; and a
source test that the engine prepares and checks the config before its one write, so a future edit cannot put
the check back after the write.

**The manual fix, confirmed.** Deleting the singular `"framework"` property and leaving the published
`frameworks` array is correct: the array asks for 10.0.0, the host's default roll-forward for a
framework-dependent app moves it to 10.0.16, and the app starts. Two conditions: the JSON must stay valid
(the array has to keep its comma), and `Microsoft.NETCore.App` 10.0.x has to be installed next to
`Microsoft.WindowsDesktop.App` 10.0.16, which is how the desktop runtime ships. If it were somehow absent,
the single-entry form naming `Microsoft.WindowsDesktop.App` 10.0.16 is the one to use instead.

**Version.** Still **0.2.4**: this hardens the release that carries the §22 fix, before anyone downloads it.

**What could not be verified here.** There is no Windows on this machine, so no install was run and no app
was started. The check, the two paths and the file they produce are proven by tests and by the published
shape, not by execution.

## 24. The code and Actions screens

Two sections of the sidebar that were stand-ins now read GitHub: «الكود» and «الإجراءات». This section
records what was built, every decision that was not obvious, and what is still unverified.

**New files**

- `src/GhNvda.Services/Code/` — the code domain: `ICodeService`, `GitHubCodeService`, `CodeText`,
  `CodeModels`, `CodeOperations`.
- `src/GhNvda.Services/Actions/` — the Actions domain: `IActionService`, `GitHubActionService`,
  `ActionText`, `ActionModels`, `ActionOperations`.
- `src/GhNvda.Services/Formatting/SizeText.cs` — a size in whole units, Latin digits, units written out.
- `src/GhNvda.App/Screens/Code/` — the tree, the file and the commit screens, with their parameters.
- `src/GhNvda.App/Screens/Actions/` — the run list and the run screens, with their parameters.
- `docs/uia-tree-code.md`, `docs/uia-tree-actions.md` — what NVDA should see, screen by screen.
- Tests: `CodeServiceTests` (19) and `ActionServiceTests` (19, eight of them a theory over the state table).

**Shared files this pass edited, and how**

- `Shell/ScreenIds.cs`: five new ids. `Shell/ScreenFactory.cs`: five cases. `Screens/ScreenContext.cs`:
  `ICodeService Code` and `IActionService Actions` added to the constructor and as properties.
  `Composition/AppServices.cs`: the two services built over the one API client and handed to the context.
  `Shell/ShellView.xaml.cs`: the two sidebar sections point at the new screens, `Navigate` builds the
  right parameter per section, `ApplyParameter` learns the five new parameter types, and the status bar
  gains `Status.Branch` while a code screen is open.
- `Contracts/Localization/LogOperationNames.cs`: five operation ids and their Arabic names, recorded in
  `contracts/CHANGES.md`. Nothing else in the contracts changed shape.
- `Contracts/Formatting/DiffFormatter.cs`: one behaviour fix, described below.
- `Resources/strings.ar.json`: 110 new keys, 614 in total; `Ar.g.cs` and `ArKeys.g.cs` regenerated by
  `tools/generate-ar.py`; the catalog validator reports 0 errors.

**Decisions**

1. **The tree is GraphQL, the commit is REST, and that is not an inconsistency.** A folder is
   `Repository.object(expression: "<branch>:<path>")` resolved to a `Tree`; a file is the same object
   resolved to a `Blob`, whose `byteSize`, `isBinary`, `isTruncated` and `text` answer both what the file
   is and whether its text is complete. A commit's changed files and their hunks are the REST commit
   endpoint, because GraphQL reports no hunks at all and `files[].patch` is the unified diff GitHub
   itself shows. Actions are REST for the same reason in the other direction: the GraphQL schema has no
   steps, and jobs without steps are the half of the answer the screen exists for.
2. **A file the app cannot show whole is refused, not truncated.** `GitHubCodeService.MaxDisplayedBytes`
   is 512 KB, and a Blob GitHub marks `isTruncated` is treated the same way. The screen then shows the
   size and one Arabic sentence. Half a file read as if it were the whole file is the worst outcome for
   a screen-reader user, who cannot see that it stops early.
3. **The branch is resolved once.** The first tree load asks the repository service for the default
   branch; every step inside the tree carries that branch in its parameter, so walking into a folder is
   one request and not two.
4. **Folders, then files, then submodules, each alphabetically.** That is GitHub's own file-browser
   order, so a reader who knows the web interface finds the same thing in the same place.
5. **A submodule says it is not opened** rather than pretending to be a folder: this app opens one
   repository at a time.
6. **Every state GitHub can send becomes one Arabic phrase.** `ActionText.State` maps the status and the
   conclusion of a run, a job and a step; a token this app has never seen reads «بحالة غير معروفة»
   rather than the raw English word. The mapping is a table in `docs/uia-tree-actions.md`.
7. **Run paging is by page number**, which is what the endpoint takes, and a next page is offered only
   while the rows already loaded are fewer than the total GitHub reported. `PagedResult.NextCursor`
   carries the page number as text.
8. **Walking into a folder moves focus into the new list.** The shell replaces the list region's screen
   and the row that held focus is gone, so the tree focuses its own first row when the parameter carries
   a path. Coming in from the sidebar still leaves focus in the sidebar, like every other list.
9. **The status bar gains one line while a code screen is open** (`Status.Branch`, a key that existed
   and was unused). The tree is branch-scoped, and the branch is the one fact a reader cannot see from
   the path.

**The DiffFormatter fix, and why it was in scope**

A removed line whose own text starts with `--` becomes `--- …` in a patch, and an added line starting
with `++` becomes `+++ …`. `DiffFormatter.Parse` dropped every line starting with `---` or `+++` as a
file header, so a removed SQL comment, a Markdown rule or a `--` flag disappeared from the diff without
a trace. It now treats a `---`/`+++` pair as a header only when the pair is followed by a hunk header (or
by nothing), and as content otherwise. The existing tests stay green; `CodeServiceTests` adds the case
that failed before. A diff that quietly loses a line is exactly the kind of defect a screen-reader user
cannot catch for himself, which is why it was fixed in the pass that started reading diffs.

**What is not verified here**

- No window was shown: there is no WPF on this machine. The three new XAML files compile under
  `EnableWindowsTargeting`, and every sentence they show is built in the services layer and tested
  there, but no key was pressed and no announcement was heard. `docs/uia-tree-code.md` and
  `docs/uia-tree-actions.md` are the specification to check with Accessibility Insights.
- Nothing was tried against the live GitHub API. Both services are tested against stubbed replies shaped
  like GitHub's documented answers.
- Reading Actions needs the `workflow` scope, which `AuthScopes.PersonalAccount` already requests, and
  the repository must let the account read its runs. A token without it gets `Error.Forbidden` from the
  existing classifier, which the screens show as an Arabic sentence with the dialog.
- GitHub omits `files[].patch` for binary files and for diffs it considers too large; the diff pane says
  so. Whether a particular repository's biggest commit falls on that side is something only the live
  service can answer.

**Numbers from this tree**

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 247 passed, 0 failed, 0 skipped.
- Catalog: 614 keys, validator 0 errors; `StringCatalogTests` green.


## 25. The merge that produced this tree

Five feature trees were merged into the r2 base one at a time, each with a build and a full test run
before the next: code and actions (r3), releases (r3), notifications (r3), settings (r1) and profile
(r4). The decisions that shaped the result:

- **The catalog is a union.** Every tree's new keys were added; where a tree and the base disagreed on a
  value, the base's Modern Standard Arabic wording won, because the base carries the MSA pass. New keys
  were read for Levantine wording: none of them needed rewriting. 796 keys in total.
- **One `SizeText`, not two.** The code tree and the release tree each brought their own. The Contracts
  one was kept (it handles gigabytes and one decimal below ten), the Services copy was deleted, and one
  expectation in `CodeServiceTests` changed with it: 1025 bytes now reads «1 كيلوبايت», not «2».
- **One `DiffPane`.** Only the base tree ever had one; no tree brought a second.
- **The App target framework is `net10.0-windows10.0.19041.0`.** The toast API is a Windows Runtime type
  and a plain `net10.0-windows` target carries no projection for it. `SupportedOSPlatformVersion` stays
  10.0.17763, the floor the app already enforces at startup, so no machine that ran before is excluded.
- **The sidebar's shortcuts are by identity, not by index.** The profile tree inserted a section before
  the log, which would have moved Ctrl+L and the account button by one. `NavigateTo(screenId)` now finds
  the section by its screen id, so a later insert cannot move a shortcut onto another screen.
- **The version is the base's.** `Directory.Build.props` still says 0.2.4; no tree changed it.

**Numbers from this tree** (the state after that merge; section 27 has the current ones)

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 441 passed, 0 failed, 0 skipped.
- Catalog: 829 keys, validator 0 errors.

## 26. The setup wizard

The installer is the same single-file setup exe; the pages are what it shows before the engine runs. The
engine keeps every guarantee it had (the runtime plan decided and said first, the runtimeconfig checked
before it is written, the previous manifest reconciled, the setup file copied in under its fixed name,
the version from the assembly), and gained one parameter: the scope and the two shortcut choices.

- **Five pages, in the familiar shape.** Welcome, scope, shortcuts, progress, finish, with one bottom bar
  whose buttons change label and availability. No custom chrome.
- **The scope decides the folder and the hive.** Current user: %LOCALAPPDATA%\GhNvda and an HKCU
  uninstall entry, so no administrator rights are needed. All users: C:\Program Files\GhNvda and HKLM.
- **Elevation is asked for when the machine-wide scope is chosen**, not when the setup starts: the
  program starts itself again with runas, carrying the scope and the shortcut choices, and that copy
  opens on the install itself.
- **Cancel exists only before the first write.** The progress page has no cancel and the window refuses
  to close while the engine is writing, because half an install is worse than none.
- **Every rule is in InstallWizard**, a pure class the tests run without a window: page order, button
  labels and availability, the point of no return, the step a percentage falls in.
- **The screenshot step used to pass --sample-data.** That name promised a shell filled with sample rows
  and delivered the demo session, which has no rows at all: the flag was a lie and the photograph proved
  nothing. It is removed; see section 28. The step now passes --demo and the picture is named for what
  it is.

What is not proven here: this machine has no Windows desktop, so the wizard has been compiled and its
rules tested, but no page has been seen or read by NVDA, and no install or uninstall has been run.


## 27. The second merge: file editing, issue writing, search, social, pull requests

Five more trees were merged into the tree of section 26 one at a time, each with a build and a full test
run before the next: file editing (r4), issue writing (r4), search (r4), social (r3) and pull requests.
The decisions that shaped the result:

- **Every shared file was merged by hand, additions only.** The five trees were cut from the r3 base,
  before the releases, notifications, settings, profile and installer-wizard passes, so each tree's copy
  of a shared file also *lacked* those passes. Taking a tree's file wholesale would have deleted them.
  That is why `ScreenIds`, `ScreenFactory`, `ScreenContext`, `AppServices`, `ShellView` and the catalog
  were merged by hand rather than copied: a tree's version of `AppPaths`, `InstallEngine`, `App.xaml` or
  `IAppSettings` is older than the base's, and the base's won.
- **The sidebar is still addressed by screen id.** The social tree needed one more step: two sections can
  share the stand-in id, so `NavigateTo(screenId)` became `NavigateSection(screenId, title)` and matches
  the title only when one is given. Ctrl+L, the account button and the repository switcher still find
  their section by id, never by position.
- **One `SizeText`, again.** Each of the five trees brought the `GhNvda.Services.Formatting` copy a second
  time. It was deleted again, the files that used it import `GhNvda.Contracts.Formatting` instead, and
  the base's expectation stands: 1025 bytes reads «1 كيلوبايت».
- **One `DiffPane`.** The pull-request tree's `DiffPane.cs` is byte-identical to the base's and its detail
  screen uses `controls:DiffPane`. The editor's `LineDiff` builds the `DiffLine` list for a change that
  does not exist on GitHub yet, and renders it through that same pane; it is a diff builder, not a
  second pane.
- **The catalog is a union.** 309 new keys went in (40 file editing, 59 issue writing, 37 search, 53
  social, 120 pull requests), 1138 in total. Where a tree and the base disagreed on a value the base's
  wording won, 76 values in all. Every new value was read for Levantine wording: none of them needed
  rewriting.
- **`tools/generate-ar.py` from the issue tree is in.** It escapes CR, LF and TAB, which the base's copy
  did not. That is what lets a catalog value hold the four-line create-confirmation question, one fact
  per line.
- **`user:follow` is in `AuthScopes`**, as approved. An account signed in before this change has to sign
  in once more before the follow row can work.
- **One defect in the pull-request tree.** `PullRequestText` read `Ar.Pr.Detail.Files` as a string, but
  the catalog's `Pr.Detail.Files.Empty` and `Pr.Detail.Files.Title` make `Files` a class, so that tree
  could not compile as delivered. It reads `Ar.Pr.Detail.Files.Title` now, which is the same words
  («الملفات المتغيرة»), and no key was added.
- **The version is the base's.** `Directory.Build.props` still says 0.2.4; no tree changed it.

**Numbers from this tree**

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 594 passed, 0 failed, 0 skipped.
- Catalog: 1138 keys, validator 0 errors; `StringCatalogTests` green.

What is still not proven: the app has never run on this machine, no screen added here has been read by
NVDA, and none of the new writes — the commit, the issue, the comment, the star, the follow, the review,
the merge — has been sent to the live GitHub API.


## 28. Three defects the first Windows screenshots showed

The first screenshots of the running app on Windows found three things that compile, pass their tests and
are still wrong. All three are fixed in this tree.

- **The consent screen said nothing.** The sign-in screen printed «يطلب التطبيق الصلاحيات التالية على
  حسابك:» and the panel under it was empty, so the one screen where the user agrees to the request did
  not say what was being requested. `ScopeText` (in `GhNvda.Contracts.Localization`) turns each scope in
  `AuthScopes.PersonalAccount` into an Arabic sentence, `Section` builds the heading plus one line per
  scope, and the screen shows that. A scope nobody described is shown by its own name instead of being
  dropped, and `ScopeTextTests` fails if a scope the app requests has no sentence, so the panel cannot go
  blank again without a red test.
- **--sample-data did not fill anything.** The flag mapped onto the demo session, which by design returns
  no data, so the second screenshot showed the demo banner and an empty pane. It was removed rather than
  kept as a name that promised rows, and then built properly: see section 29.
- **The demo account was called "demo" in the top bar.** `AccountInfo.DisplayLabel` falls back to the
  login, and the demo login is the Latin word the shell compares against, so a Latin tab sat among the
  Arabic ones. The demo account now carries `Auth.Demo.AccountLabel` («حساب تجريبي») as its display name;
  the login itself stays `demo`, so every identity check is unchanged.

**Numbers from this tree**

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 601 passed, 0 failed, 0 skipped.
- Catalog: 1151 keys, validator 0 errors.

What is still not proven: none of these three fixes has been seen on Windows. The scopes panel, the demo
label and the removed flag are compiled, tested where they can be tested without a desktop, and the next
screenshot run is what confirms them.


## 29. The sample session: rows without a GitHub account

The screenshot that caught the empty permission panel is the only check that has ever caught a defect of
that kind, and it could not catch one on a list, because every list in the demo session was empty. This
section is the fix: a session that renders rows.

- **The session is the services, not a mode inside them.** `src/GhNvda.Services/Sample` holds
  `SampleData` (the rows) and one class per interface the screens already consume:
  repositories, issues, notifications, releases, code, the code write side, actions, profiles, pull
  requests, search and social. `AppServices.Create(sampleData: true)` builds those instead of the GitHub
  ones, so no screen knows the difference; the only places that do are the switch, the status bar and the
  demo banner.
- **The rows are plausible, not lorem.** Four repositories with Arabic descriptions on Latin names, four
  issues with numbers, labels and a comment thread that includes the viewer's own comment (so the edit
  action has a target), four notifications with reasons and subject types, two releases with files and
  sizes, three tags, a tree and a README, a commit with a real patch, three workflow runs and one run with
  jobs and steps, a profile with counts, three pull requests and one in full with comments, a review, two
  commits and two changed files with diffs, four starred repositories, a star and watch state, composer
  labels and assignees, and a search result of each kind. Every list returns at least three rows.
- **The session says it is sample data.** `App.Sample.Banner` («بيانات تجريبية: … ليست من GitHub …») is the
  first line of the status bar on every screen of the session, so no screenshot can be mistaken for a real
  account. `--sample-data` is the switch that turns it on; `--demo` still exists and still shows nothing.
- **The shell opens inside the sample repository** when the session is on, so the issues, pull requests,
  code, actions and releases sections have a repository instead of asking for one.
- **A section can be named from the command line.** `--section <screen id>` (or `--section=<id>`) opens
  that sidebar section after the session starts, which is what lets the screenshot step photograph a
  section without a mouse. It is a test hook, like `--demo`, and it does nothing on a real launch.
- **One picture per section.** `tools/capture-screenshots.ps1` photographs the sign-in screen and then all
  thirteen sidebar sections, each named for the section. A section that cannot be photographed is named
  and skipped in the report instead of failing the other twelve. The step also stopped hard-coding the
  app's output folder: the target framework carries the Windows version, so it finds the newest built exe.
- **The blank-list defect now fails a test.** `SampleSessionTests` asks every list for its first page and
  every detail for one record: a list that comes back empty, or a detail with no comments, no files, no
  jobs or no assets, is red before anyone takes a screenshot.

**Numbers from this tree**

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 620 passed, 0 failed, 0 skipped.
- Catalog: 1152 keys, validator 0 errors.

What is still not proven: no screenshot has been taken with the sample session yet — this machine has no
Windows desktop. The rows, the marker, the switch and the section hook are compiled and covered by tests;
the first Windows run of the capture step is what shows the thirteen pictures.


## 30. The --section defect: thirteen screenshots of one window

The Windows run of the capture step produced fourteen files and twelve of them were byte-identical: every
section shot showed the repository list. Each shot passed its own check (a picture was written, the report
said right-to-left), so the step reported success while photographing the same window thirteen times.

The cause was ordering, not the switch. `--section` navigated correctly, and then the shell's own load step
ran afterwards and opened the configured start section over it. A request made before the window had loaded
was silently replaced by a preference.

- **A request wins over the setting, in one place.** The sidebar's thirteen sections moved into
  `GhNvda.Services.Shell.ShellSections` — the id, the title's catalog key and whether the section needs a
  repository — and `ShellSections.Start(requested, configured)` is the rule: the requested section, then the
  configured one, then the first. The shell builds its sidebar from that table and opens the start section
  through that rule, so the list the tests see is the list the app shows and there is no second place for
  the ordering to be wrong.
- **A section that cannot open says so.** `ShellSections.CanOpen(id, hasRepository)` refuses the sections
  that belong to a repository when there is none, and `ShellView.OpenSection` returns false rather than
  opening whatever was already on screen. The sample session opens inside `firas/qalam`, so every one of
  the thirteen has what it needs.
- **The picture is checked against the app's own answer.** The layout report now carries `ScreenId`, the id
  of the screen in the list region, and the app rewrites the report on every navigation. The capture step
  compares it with the section it asked for and records a mismatch as a skip by name instead of counting it
  as a success. A picture cannot say which screen it shows; this file can.
- **The test that would have caught it runs here.** `ShellSectionsTests` walks all thirteen ids: each one is
  known, each one opens when it is requested over a different configured section, the repository sections
  refuse to open without a repository, every title key is in the catalog, and the ids the capture step names
  are the ids the shell has. Two of those are source checks on `ShellView.xaml.cs`: the sidebar comes from
  the table, and the start section is decided by the rule with the request first — the two lines whose
  absence produced twelve identical pictures.

What is still not proven: the fix has not been seen on Windows. The rule, the table, the refusals and the
report field are compiled and covered here; the next capture run is what shows thirteen different pictures.


## 31. The assistant merge: the last tree of this round

The assistant arrived last, cut from an older base, so the same rules applied as in sections 25 and 27:
every shared file was merged by hand, additions only, and the base's newer work won wherever the two
disagreed. What is specific to this tree:

- **The target framework is ours.** The tree still said `net10.0-windows`; the app keeps
  `net10.0-windows10.0.19041.0` with `SupportedOSPlatformVersion` 10.0.17763.0, because the toast API is a
  Windows Runtime type that a plain target carries no projection for. Nothing was lowered.
- **Both sets of constructor parameters.** `ScreenContext` now takes the assistant session and the tool
  runner beside the services the other merges added, and exposes `CurrentAssistantContext`, which the shell
  fills from the last screen that published one.
- **The sidebar's assistant section is a table entry, not a hard-coded node.** `assistant.chat` went into
  `ShellSections` with its catalog key, so the shell's own load rule, the section refusal and the capture
  step all see it: fourteen sections now, and the capture step photographs fourteen pictures.
- **The Copilot SDK is referenced without its runtime.** `Microsoft.Copilot.SDK` 2.0.16 plus
  `CopilotSkipCliDownload` keeps a ~440 MB bundle out of every build output; the app installs the runtime
  on demand under `%LOCALAPPDATA%\GhNvda\copilot`, and the version the installer looks for is stamped into
  the assembly from the package's own props, not written down. The restore works on Linux: this build
  succeeded on the box that has no Windows.
- **One `SizeText`, for the third time.** The tree brought the `GhNvda.Services.Formatting` copy again; it
  was deleted and `AssistantView` imports `GhNvda.Contracts.Formatting`, where the one implementation
  lives.
- **The editor and the assistant share `CodeFileView`.** The tree made it an `IAssistantContextSource` to
  publish the open file's text; the editor tree had already added the edit button and the review step.
  Both are in: the file screen opens the editor and hands the assistant its text.
- **The catalog is a union again.** 132 new keys (assistant and agent), 1284 in total; the new values were
  read for Levantine wording and none needed rewriting.
- **Two small contract additions**, both in `contracts/CHANGES.md`: the three assistant log ids and
  `LogMessages.AssistantFailed`.

**Numbers from this tree** (the state after that merge; section 32 has the current ones)

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 675 passed, 0 failed, 0 skipped.
- Catalog: 1284 keys, validator 0 errors.

What is still not proven: none of the assistant has run. The providers have never been called, the Copilot
runtime has never been downloaded, DPAPI has never encrypted a key on Windows, and no permission dialog
has been read by NVDA. The tests cover the prompt building, the failure classification, the SSE reader, the
gate's decisions and the review reminder; everything that needs a network, a key or a desktop is compiled
and unexercised.

## 32. The agent's hands: the tool layer on the merged tree

The assistant could read one file. This section is the layer that lets it act, wired on the merged tree
rather than on the tree the assistant was built in, so the merge agent holds one tree and not two.

**The runner**

`src/GhNvda.Services/Assistant/AgentToolRunner.cs` takes the app's own services - code, code edits,
issues, pull requests, actions - and one function that reads the current grants. Every call goes through
`AgentGate.Decide` first: no grant, no call, and the sentence the user hears names both the action and the
missing permission. A granted call is carried with the app's token, never the model's, and every call
leaves a log line whether it ran or was refused.

Five actions are carried, because the app's services carry them:

| Action | Service call |
| --- | --- |
| read a file | `ICodeService.GetFileAsync` |
| write a file and commit it | `ICodeEditService.OpenAsync`, then `CommitAsync` with the blob hash it read |
| comment on an issue or a pull request | `IIssueService.AddCommentAsync` |
| read a workflow run | `IActionService.GetRunAsync` |
| merge a pull request | `IPullRequestService.MergeAsync`, method merge, squash or rebase |

The other three were added last, because the assistant's own brief needs them: a build that cannot be
started is not a build, and a change that cannot be proposed is not a change.

| Action | Endpoint, read from GitHub's docs on this date |
| --- | --- |
| create a branch | `GET /repos/{owner}/{repo}/git/ref/heads/{branch}` for the source commit, then `POST /repos/{owner}/{repo}/git/refs` with `refs/heads/...` and that sha |
| open a pull request | `POST /repos/{owner}/{repo}/pulls` with `head`, `base`, `title`, `body`, `draft` |
| trigger a workflow | `POST /repos/{owner}/{repo}/actions/workflows/{workflow_id}/dispatches` with `ref` and optional `inputs` |

Two facts from those pages are load-bearing here. The dispatch endpoint answers 200 with the run it
started (`workflow_run_id`, `run_url`, `html_url`), not an empty 204, so the sentence names that run and
carries its address; a reply without a number still counts as started, and the sentence says the number
has not come back rather than reporting a failure. And a pull request is opened as a draft unless the call
asks for ready, so nothing notifies a reviewer by accident. `Agent.Tool.NotAvailable` stays in the catalog
for any action a later build declares and cannot carry; nothing in this build reaches it.

A write is a change to an existing file, never a new one: the blob hash a commit needs comes from reading
the file first, and a path that is not there comes back as a failure rather than as a create. Creating a
file is a different decision from changing one, and the app already has the editor screen for it.

**Function calling**

`src/GhNvda.Services/Assistant/AiToolCalling.cs` holds the eight declarations, the one place their
arguments are read, and the two types the loop passes around (`AiStep`, `AiToolExchange`).
`IAiToolProvider` is the provider-side capability; `AssistantSession` runs the loop.

- **Gemini** (`GeminiProvider.Tools.cs`): the Interactions endpoint with `tools[]` of
  `{"type":"function","name","description","parameters"}`, a `function_call` step back with `id`, `name`
  and `arguments`, and the result returned as a `function_result` step carrying `call_id`. The
  declarations are re-sent on every round, which the documentation requires. Read from
  https://ai.google.dev/gemini-api/docs/function-calling.
- **OpenRouter** (`OpenRouterProvider.Tools.cs`): `tools[]` in the OpenAI shape, `choices[0].message
  .tool_calls[]` back, and the result returned as a `{"role":"tool","tool_call_id":...}` message after the
  assistant message that asked. Read from https://openrouter.ai/docs/features/tool-calling.
- **Copilot** is not a tool provider and stays that way. Its own first-party tools are still refused at
  both `Permissions.OnRequest` and `Hooks.OnPreToolUse`, and it never reaches this surface, so the GitHub
  actions stay the app's operations behind the gate rather than the model's tools.

The loop is at most four rounds. Each outcome is appended to the answer's text as its own line, so a
reader hears what changed inside the same answer instead of a second window appearing. A refusal goes back
to the model too, so it can explain rather than retry blindly.

**Shared files touched, all additive**

- `Resources/strings.ar.json`: ten keys added (`Agent.Tool.CanDo`, `Agent.Tool.Committed`,
  `Agent.Tool.Commented`, `Agent.Tool.Merged`, `Agent.Tool.BranchCreated`, `Agent.Tool.PullRequestOpened`,
  `Agent.Tool.PullRequestOpenedDraft`, `Agent.Tool.WorkflowStarted`, `Agent.Tool.WorkflowStartedUnknown`,
  `Agent.Change.ReadRun`). Catalog 1294 keys. No existing value changed except `Agent.Tool.CanDo`, which
  this work added in the first place and now lists the three new actions.
- `src/GhNvda.Services/Assistant/AgentPermissions.cs`: `AgentToolCall` gained `Number`, `Content`, `RunId`,
  `Message` and `Title`; the comment sentence and the read-run sentence now use the number and the run.
- `src/GhNvda.Services/Assistant/AgentToolRunner.cs`: rewritten over the merged tree's services.
- `src/GhNvda.Services/Assistant/AssistantSession.cs`: `Tools` property and the loop.
- `src/GhNvda.Services/Assistant/GeminiProvider.cs`, `OpenRouterProvider.cs`: the class line only, to
  become `partial` and declare `IAiToolProvider`.
- `src/GhNvda.App/Composition/AppServices.cs`: three lines - the runner over the merged services, and the
  session pointed at it.
- New service writes, each in its own file beside the service: `Code/GitHubCodeEditService.Writes.cs`
  (`CreateBranchAsync`), `Actions/GitHubActionService.Writes.cs` (`DispatchWorkflowAsync`),
  `PullRequests/GitHubPullRequestService.Writes.cs` (`CreatePullRequestAsync`). The three interfaces gained
  one method each, and the sample session implements them so the demo screens keep working.
- Tests: `AgentToolRunnerTests.cs` extended, `AssistantToolLoopTests.cs` new.

**Numbers from this tree**

- `dotnet build GhNvda.sln -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
- `dotnet test GhNvda.sln`: 691 passed, 0 failed, 0 skipped.
- Catalog: 1294 keys.

**What is still not proven**

The same three things as section 28, plus the two tool round shapes: no Gemini key and no OpenRouter key
have been used, so the function-call request and its result step have been written from the providers'
documentation and exercised only against a scripted provider. The three new writes have never reached
GitHub: the endpoints, their bodies and their replies are the documented ones, and the tests drive them
through the runner and a fake service, not through the network. Nothing has run on Windows, no NVDA has
read the sentences, and the Copilot entitlement path is still unexercised.

## 33. Actions: the log, the artifacts and the three actions on a run

Section 24 built the run list and the run with its jobs and steps. This pass closes the rest of the area:
reading a job's log and a step's log, listing a run's artifacts and downloading one, and the three actions
GitHub allows on a run (run it again, run its failed jobs again, stop it).

**New files**

- `src/GhNvda.Services/Actions/RunActions.cs` — `RunActionBlocker`, `RunActionPlan` and
  `RunActionPlanner`: the pure rule for what may be done to a run.
- `src/GhNvda.Services/Actions/IActionDownloader.cs` — the two reads that leave the JSON API (a log, an
  artifact) and their requests and results.
- `src/GhNvda.Services/Actions/GitHubActionDownloader.cs` — the implementation: follows the 302 itself,
  drops the token on the way, reads a log up to 256 KB, streams an artifact to disk through a `.part` file.
- `src/GhNvda.Tests/ActionDownloaderTests.cs` — eight tests over the redirects, the token, the cut log, the
  saved zip and the 410.

**Files that changed**

- `Services/Actions/ActionModels.cs`: `WorkflowArtifact` added.
- `Services/Actions/IActionService.cs`: four members added — `GetArtifactsAsync`, `ReRunAsync`,
  `ReRunFailedJobsAsync`, `CancelRunAsync`.
- `Services/Actions/GitHubActionService.cs`: the artifacts page, with its own response shapes.
- `Services/Actions/GitHubActionService.Writes.cs`: the three POSTs, each with its documented status.
- `Services/Actions/ActionText.cs`: the log text, the artifact rows, the plan lines, the three questions
  and the three result sentences.
- `Services/Actions/ActionOperations.cs`: six operation ids.
- `App/Screens/Actions/ActionRunView.xaml` and `.xaml.cs`: the log section, the artifacts section and the
  actions section.
- Tests: `ActionServiceTests.cs` grew by twenty-two facts.

**Shared files this pass edited, and how**

- `Contracts/Localization/LogOperationNames.cs`: six ids and their Arabic names, recorded in
  `contracts/CHANGES.md`. Nothing else in the contracts changed shape.
- `Screens/ScreenContext.cs`: one constructor parameter (`IActionDownloader actionDownloads`) at the end of
  the list, and one property.
- `Composition/AppServices.cs`: the downloader built over the same token session and the same Downloads
  folder a release file uses, and handed to the context.
- `Services/Sample/SampleServices.cs` and `Services/Sample/SampleData.cs`: `SampleActions` implements the
  four new members, and the sample run has three artifacts, one of them expired.
- `Resources/strings.ar.json`: 53 new keys, 1347 in total; `Ar.g.cs` and `ArKeys.g.cs` regenerated by
  `tools/generate-ar.py`.
- `docs/uia-tree-actions.md` and `docs/api-endpoints.md`: the new sections, the ten endpoints and the
  judgment call recorded below.
- Two test doubles that implement `IActionService` (`AgentToolRunnerTests`, `AssistantToolLoopTests`) gained
  the four members, so the assistant's own tests keep compiling. The assistant and its permission model
  are untouched: `AgentToolRunner` still declares its eight actions and nothing here reaches it.

**Decisions**

1. **A step's log has its own endpoint.** GitHub documents
   `GET /repos/{owner}/{repo}/actions/jobs/{job_id}/steps/{step_number}/logs` for one step, so the app asks
   for exactly the step the reader chose. The alternative, downloading the whole job's log and cutting it
   by the `##[group]` markers GitHub's own log viewer uses, is not documented anywhere and would put a
   guess between the reader and the text.
2. **A log is cut at 256 KB and says so.** A job log has no documented ceiling; tens of megabytes in a
   `TextBox` is a window that stops answering. The cut is a sentence at the end of the pane, because a
   reader who cannot see the window cannot tell that a file stops early. This is the same rule section 24
   applied to a file too large to show, with one difference: there the file is refused, here the first part
   is shown, because a log is read from its beginning.
3. **Every log line is isolated before it reaches the pane.** A log is Latin text in a right-to-left
   window; without an isolate per line, the bidi algorithm moves each line's punctuation to the wrong end.
   A line that already carries bidi controls is left exactly as it is, so nothing is isolated twice.
4. **The three actions are decided before they are offered.** `RunActionPlanner` offers a re-run only once
   the run has finished, a re-run of the failed jobs only when something actually failed, and a cancel only
   while the run is going. GitHub documents 409 for a cancel of a finished run and 403 for a re-run of one
   that is still going, but not the full set of legal states, so the rule is written down in
   `docs/api-endpoints.md` as a judgment call rather than presented as GitHub's own.
5. **`neutral` and `skipped` are not failures.** A skipped job was skipped by the workflow's own condition,
   and running it again would skip it again. So a run whose only job was skipped offers no failed-job
   re-run, and the pane says why.
6. **409 is its own sentence.** A cancel that GitHub refuses because the run had already finished says
   «رفض GitHub إلغاء العملية لأنها لم تعد جارية» and not the generic failure, and the run is read again so
   the screen shows the state that made the cancel impossible.
7. **An expired artifact is refused before the request.** The row says it cannot be downloaded, the button
   answers in Arabic, and GitHub's 410 is only ever seen if the artifact expires between the listing and
   the click, in which case it is reported as «غير موجود».
8. **The artifact's own size is not used to check the download.** For a release file the byte count is
   compared with what GitHub reported; for an artifact the reported `size_in_bytes` describes the artifact,
   not the zip the API streams, so the download records what arrived instead of refusing a complete file
   over a number that measures something else.
9. **The screen is read again after an action.** A re-run starts a new attempt, and the attempt number and
   the state are GitHub's facts: the screen reloads and the sentence that says what was requested stays on
   the status line, so it never looks like it is still loading.
## 33. Code browsing and search: branches, history, blame, commits, and seven kinds of search

This pass filled the two gaps in the code and search areas: the code screens could read one folder, one
file and one commit at one branch and nothing else, and search covered four kinds with no qualifiers.

**New files**

- `src/GhNvda.App/Screens/Code/CommitListView.xaml`, `.xaml.cs` — the commits of a branch, or one file's
  history, in the detail region.
- `src/GhNvda.App/Screens/Code/BlameView.xaml`, `.xaml.cs` — one file line by line, each line with the
  commit that last changed it.

**Files changed in the area**

- `Services/Code/CodeModels.cs`: `CodeRefKind`, `CodeRef`, `RefList`, `BlameLine`, `BlameFile`.
- `Services/Code/ICodeService.cs`: three methods, `GetRefsAsync`, `GetCommitsAsync`, `GetBlameAsync`.
- `Services/Code/GitHubCodeService.cs`: the two queries and the commits call behind them, with their
  payload classes.
- `Services/Code/CodeText.cs`: the sentences for a ref, a commit row, a history line and a blamed line,
  plus `StateSentence` so the file screen and the blame screen word a binary file the same way.
- `Services/Code/CodeOperations.cs`: three operation ids.
- `Services/Search/SearchModels.cs`: three more kinds, `SearchQualifier`, `SearchQualifiers`,
  `SearchQueryRules`, `Sha` on a row, and the qualifiers in `ShownSearch`.
- `Services/Search/GitHubSearchService.cs`: the two endpoints, the two mappings, and the qualifier
  composition.
- `Services/Search/SearchText.cs`: the new rows, the qualifier names and the ignored-qualifiers sentence.
- `Services/Sample/SampleData.cs`, `SampleServices.cs`: refs, commits, blame and the three new kinds, so
  the sample session still shows every screen.
- `Screens/Code/CodeTreeView.xaml`, `.xaml.cs`: the branch and tag switch, the commits button, `Ctrl+H`.
- `Screens/Code/CodeFileView.xaml`, `.xaml.cs`: the history and blame buttons, `Ctrl+H` and `Ctrl+B`.
- `Screens/Code/CodeParameters.cs`: `CommitListParameter`, `BlameParameter`, two screen ids.
- `Screens/Search/SearchParameters.cs`, `SearchResultsView.xaml`, `.xaml.cs`: seven kinds, seven
  qualifier fields, the clear button, `Ctrl+1` to `Ctrl+7`, and the new places a row opens.
- `docs/uia-tree-code.md`, `docs/uia-tree-search.md`: what NVDA should see on the two new screens, the
  switch, and the qualifier table with the kinds each one applies to.
- Tests: `CodeServiceTests` (+10), `SearchServiceTests` (+9) and `SearchTextTests` (+2). The two fake
  code services in `AgentToolRunnerTests` and `AssistantToolLoopTests` gained the three new members, so
  both shared test files changed by three short methods each.

**Shared files this pass edited, and how**

- `Shell/ScreenIds.cs`: two ids, `code.commits` and `code.blame`.
- `Shell/ScreenFactory.cs`: two cases.
- `Shell/ShellView.xaml.cs`: two cases in `ApplyParameter`, so the status bar keeps the branch while a
  commit list or a blame screen is open. Nothing else in the shell changed, and no sidebar section was
  added: both screens are reached from the code screens they belong to.
- `Contracts/Localization/LogOperationNames.cs`: three log ids and their Arabic names, recorded in
  `contracts/CHANGES.md`.
- `Resources/strings.ar.json`: 55 new keys, 1349 in total, and one existing value changed,
  `Search.Hint.Kinds`, from "Ctrl مع 1 إلى 4" to "Ctrl مع 1 إلى 7"; `Ar.g.cs` and `ArKeys.g.cs`
  regenerated by `tools/generate-ar.py`; the validator reports 0 errors.
- `Resources/glossary.ar.json` and `localization/docs/glossary.md`: one term, `blame` = «مسؤولية الأسطر»,
  with «اللوم» rejected. A screen that showed «اللوم» would name a person as the accused instead of naming
  the commit that changed the line.
- `NOTES.md`: this section.

**Decisions**

1. **Branches and tags are one GraphQL query per prefix, read to a limit.** `refs(refPrefix:)` with
   `pageInfo`, three pages of a hundred at most. Past that the list says it is not the whole list
   (`Code.Ref.Truncated`) instead of showing a short one as complete. A failure here never blocks the tree:
   the folder is still readable at the branch it opened on, and the status line says the switch is missing.
2. **Switching a ref keeps the path.** GitHub's own file browser does the same. A path that is gone at the
   new ref answers `Code.Tree.Error.NotFound`, and the up button is the way out. Landing on the root would
   have been safer and would also have lost where the reader was.
3. **The commits list and the file history are one screen and one call.** The commits endpoint takes a
   `path`, and the commits that touched a path are that file's history. `CommitListParameter.Path` is what
   tells the two apart, and it decides the title, the scope line and the empty sentence.
4. **The commits endpoint reports no total, so no total is invented.** `PagedResult.TotalCount` carries the
   number of rows loaded, and a next page is offered only after a full page came back. The screen says how
   many it loaded rather than a number GitHub never sent.
5. **The commit list opens in the detail region, not the list region.** The tree stays in region 3 where
   the reader left it, and the drill-down happens in region 4, which is where the commit screen already
   opens. A list in the detail region is unusual in this app; here it keeps the reader's place.
6. **Blame is GraphQL, and it reads the text in the same request.** `Commit.blame(path:)` reports line
   ranges and the commit behind each range, not the lines themselves, so the blob's `text` comes back
   alongside it. Without that the screen could say who wrote a line and never what the line is.
7. **A file the app cannot read whole is not blamed.** Binary, oversized and truncated files get the same
   `Code.File.State.*` sentence the file screen uses, no rows, and `Code.Blame.NoText` in the status line.
   A list of line numbers with nothing behind them would be worse than a sentence.
8. **Search has seven kinds and three endpoints.** Repositories, issues and pull requests, code, commits,
   and accounts, which is one endpoint for both users and organizations with `type:user` / `type:org`.
9. **A qualifier is only sent where GitHub documents it.** `SearchQualifiers.AppliesTo` is that table, and
   the ones a kind cannot use are named in the status line after the count. Sending an unsupported
   qualifier would come back as a short or empty list, which a reader would take for "nothing matched".
10. **A qualifier alone can carry a search, except in code search.** That is what makes an organization row
    work: it opens the repository search with `org:<login>` and no words. GitHub refuses a code search with
    no term, so the screen says `Search.Status.NeedsWords` and spends no request.
11. **An organization opens its repositories, not a profile.** The profile screen asks GitHub for a `user`,
    and an organization is not one, so a profile screen would have said "not found" about an account that
    exists. The organization qualifier is the page GitHub itself shows.
12. **`state:merged` is written `is:merged` for pull requests.** GitHub has no `state:merged`; the app
    writes the qualifier GitHub documents for the value the reader typed.
13. **A row's kind comes from the reply.** As with issues and pull requests, an account row is a user or an
    organization according to the reply's `type`, not according to the kind that was searched for.

**Numbers from this tree**

- `dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true`: 0 warnings, 0 errors.
  The WPF project compiles too, so the new XAML was compiled to BAML and its named fields were generated.
- `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj`: 718 passed, 0 failed, 0 skipped (691 before this pass).
- Catalog: 1347 keys; `tools/generate-ar.py` regenerated `Ar.g.cs` and `ArKeys.g.cs`; the validator reports
  the same 20 errors and 279 warnings it reported before this pass, none of them in a key this pass added,
  and no key this pass added is unused.
- One defect the compiler caught and a reading would not have: a catalog key of the form
  `Action.Action.*` generates a nested class named `Action` inside `Ar.Action`, which C# refuses
  (CS0542, "member names cannot be the same as their enclosing type"). The validator's keyword rule does
  not cover that, so the keys are `Action.Command.*`. Worth knowing for the other trees.

**What is not verified here**

- No window was shown, so no NVDA and no TalkBack read the new sections, and nothing has been looked at
  with Accessibility Insights. `docs/uia-tree-actions.md` is the
  specification to check with Accessibility Insights, including the two new "what to check" items about a
  Latin log line keeping its order and an expired artifact being refused.
- Nothing reached the live GitHub API. The paths, the status codes and the reply shapes come from GitHub's
  own OpenAPI description; the tests drive the service and the downloader through stubbed replies shaped
  like it. Two things only the live service can settle: whether a job log ever arrives gzip-encoded (the
  handler asks for no encoding, and the app does not decompress), and whether `size_in_bytes` of an
  artifact is the zip's size, which is why decision 8 does not depend on it.
- Reading a log needs the `workflow` scope, which `AuthScopes.PersonalAccount` already requests, and the
  repository must let the account read its runs and its artifacts.
  The WPF project and its XAML compile, so the two new screens and the three edited ones are valid XAML.
- `dotnet test GhNvda.sln`: 712 passed, 0 failed, 0 skipped (691 before this pass, plus the 21 added here).
- Catalog: 1349 keys, validator 0 errors; `StringCatalogTests` green.
- The first build of the tree failed in the test project only: the two fake `ICodeService` implementations
  did not implement the three new members (CS0535), and four of the new tests had wrong expectations about
  the text they compared (a path that is normalized before it is sent, and two catalog values that are
  text rather than keys). All five were fixed and the build and the suite are green as reported above.

**What is not verified here**

- No window was shown, no key was pressed and no announcement was heard. The build proves the XAML is
  valid, not that it lays out well; `docs/uia-tree-code.md` and `docs/uia-tree-search.md` are the
  specification to check with Accessibility Insights.
- Nothing was tried against the live GitHub API. The three new calls are tested against stubbed replies
  shaped like GitHub's documented answers: `refs` with `pageInfo`, the REST commits array, and
  `blame.ranges`.
- **A file's history does not follow renames.** The commits endpoint filters by path, and a path that was
  renamed stops at the rename. The screen is the history of the path, not of the file; a renamed file's
  older commits are missing and nothing on screen says so. That is the one place this pass falls short of
  "full history", and it is a limit of the endpoint.
- The blame of a very large file is read whole, because GraphQL `blame` has no paging: the app's own
  512 KB limit is what keeps that bounded, and a file past it is refused rather than half-blamed.
- Whether `language:` narrows an organization search the same way it narrows a user search is read from
  GitHub's users page, which documents both account kinds on one page. It has not been tried live.

---

## The wiki is a git client now (0.4.0, the wiki pass)

The wiki screen used to read one page by name and say, in Arabic, that it could not list or edit anything,
because GitHub's REST and GraphQL APIs have no wiki endpoints. That was true and it was the whole feature.
The user asked for the wiki GitHub actually gives him, so the app now carries a git client and works on the
wiki's own repository: `https://github.com/{owner}/{repo}.wiki.git`.

**What changed**

- `GitWikiService` (LibGit2Sharp 0.32.0, libgit2 2.0.324) replaces `GitHubWikiService`. Every call clones
  into `%TEMP%/GhNvda-wiki-<guid>`, does its work, and deletes the folder in a `finally`. All of it runs on a
  thread-pool thread, so nothing blocks the window.
- `IWikiService` is five operations: `GetSnapshotAsync` (the page list and one page from the same clone),
  `CreatePageAsync`, `UpdatePageAsync`, `DeletePageAsync`. A write returns the wiki **read back from the
  remote**: clone, change, commit, push, fetch, then build the snapshot from `refs/remotes/origin/<branch>`.
  The screen never shows what the app hoped it wrote.
- A push the remote refuses because someone else pushed first is `WikiConflictException`, never a force. It
  carries the wiki as GitHub holds it now (fetched after the refusal), and the screen says so in Arabic and
  keeps the reader's text so the edit can be retried against the current page.
- A create that names a page that already exists is `WikiPageExistsException` and writes nothing.
- No wiki at all is `WikiUnavailableException` with one of three reasons, each with one Arabic sentence and
  one action: never initialised (open the wiki to create the first page), switched off (open the repository
  settings), or not visible to this account (open the repository). The reason comes from the repository's
  own `has_wiki`, read through the API client, because the clone's 404 cannot tell the three apart.
- The screen: a real `ListBox` of the wiki's pages, the page's Markdown, and the three writes. The editor is
  part of the screen rather than a dialog, because a dialog is a second window a reader has to find.
- Credentials: the account's own token as the password of an HTTPS git credential, with the login as the
  user name; commits are signed `{login} <{login}@users.noreply.github.com>`, which is the address GitHub
  attributes to the account.

**Strings**: 2098 keys. Removed `Wiki.Page.ReadOnly`, `Wiki.Page.HowTo` and `Wiki.Page.Limits`, because the
app can now write and they said it could not. Added the list, the three writes, the editor, the three
"no wiki" cases and their actions, and four log operations.

**Tests**: 908 passed, 0 failed (888 before this pass). `WikiServiceTests` was rewritten around the new
service: the pure naming rules, and the whole clone/commit/push/fetch path against a real bare repository on
the test machine, reading the result back from the remote branch instead of the working copy. One existing
test in `CommunityScreenTests` was replaced: `TheWikiScreenOffersNoWriteControlAndSaysWhyItCannot` held the
old rule that the screen cannot write, which the user reversed. Its replacement holds the new rule.

**Size**

| publish (win-x64, Release) | bytes |
| --- | --- |
| framework-dependent app, before | 57,493,486 |
| framework-dependent app, with LibGit2Sharp | 60,076,490 |
| difference | 2,583,004 (2.46 MiB) |

`LibGit2Sharp.dll` is 514,560 bytes and `git2-5853918.dll` is 2,012,160; both are in the publish output, and
the deflated size of the two is 1,242,250 bytes. The release carries two payloads (the framework-dependent
app and the self-contained runtime), so `payload.zip` grows by about 5.2 MB uncompressed and the installer's
own compressed file by at most about 2.5 MB. The user was told to expect 5 to 10 MB.

**What is not verified here**

- Nothing reached GitHub over the network. The clone, commit, push, fetch, conflict classification and the
  three "no wiki" cases are proved against a local bare repository, which is the same libgit2 code path; what
  only GitHub can settle is its credential handling, its refusal text on a stale push, and the moment it
  creates the `.wiki.git` repository.
- No window was shown: the XAML compiles and the screen is held by reading its source, not by pressing a key
  with NVDA or TalkBack. `docs/uia-tree-wiki.md` is the specification to check with Accessibility Insights.
- The self-contained publish was run (`--self-contained true -r win-x64` with single-file and
  `IncludeNativeLibrariesForSelfExtract=true`) and it produced a 189,738,866-byte exe, so the native library
  packages; the installer itself was not built here, because `tools/make-release.ps1` needs Windows
  PowerShell and a payload it writes itself.

**The one defect Windows CI found (run 51314984360)**

The two "no wiki" tests built their address as `"file://" + Path.Combine(GetTempPath(), …)`. On Linux that
is `file:///tmp/…` and libgit2 reads it; on Windows it is `file://C:\Users\…`, which libgit2 rejects with
"the filename, directory name, or volume label syntax is incorrect" before the service classifies anything,
so both tests failed there and passed here. Fixed at the source rather than in the assertion: the address is
now `new Uri(existingEmptyFolder).AbsoluteUri`, which is a real file URL on both platforms, and the folder
exists and holds no repository, so libgit2 fails the same way everywhere. `IsMissing` also learned
"cannot find", because Windows words a missing path differently from Linux. The assertions are unchanged:
a never-initialised wiki and a switched-off wiki are still two different reasons with two different actions.
