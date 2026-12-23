# GhNvda — عميل GitHub لسطح المكتب، عربي بالكامل، مع NVDA

A Windows desktop GitHub client: Arabic only, right-to-left, and every control reachable and announced by
NVDA. C# with WPF on .NET 10 LTS.

This tree is the app: the solution layout, the frozen contracts every work package builds against, the
app shell with its five regions, the accessible controls the screens are built from, the sign-in screen
wired to the real OAuth device flow and the DPAPI token store, the API client with its retries and rate
limits, the repository list, the issue list and the issue detail, writing issues and commenting and
closing them, the file tree and the file view with an editor that reviews its own diff before it commits
to the branch, the code and Actions screens, the release list, the release detail with the download of a
release file and the progress a reader can follow, pull requests with their files, review and merge, the
top-bar search over repositories, issues, pull requests and code, starring, watching, following and the
starred list, the notification inbox, the settings screen, the profile screen, the AI assistant with its
three providers and its permission gate, an in-app error log, our own installer, and the tests that hold the Arabic catalog, the Latin digits, the diff formatter, the
paging, the download path rules and the install path rules in place.

- **Build and run:** `BUILD.md` (Arabic and English). Short version: `build.cmd`, then `run.cmd`.
- **Installer:** `BUILD.md`, section "Installer". `C:\Program Files\GhNvda`, shortcuts, uninstall entry.
- **Decisions and what is next:** `NOTES.md`.
- **Accessibility tree the code aims at:** `docs/uia-tree-shell.md`.
- **Strings:** `Resources/strings.ar.json` is the only file with visible text. After editing it run
  `python tools/generate-ar.py` and build. Never put Arabic text in code.
- **Looking at the screens without an account:** `GhNvda.App.exe --sample-data` opens the same screens over
  fixed sample rows, and `--sample-data --section issues.list` opens one section directly. The status bar
  says the data is sample data on every screen of that session.

Current state: it compiles with zero warnings and 888 tests pass, and the catalog holds 2069 keys. A
signed-in account opens its repositories, their issues, their pull requests, their releases, their code
and their workflow runs from GitHub; it can write an issue, comment on one, edit its own comment, close
or reopen it; it can edit a file, read the diff of its own edit and commit it to the branch; it can
star, watch and follow, and read its starred list; it can review and merge a pull request; and it can
search repositories, issues, pull requests and code from the top bar. A release file downloads with
progress a screen reader follows and the path it was saved to spoken at the end. It also shows the
notification inbox, the settings screen and any profile the app links to. The demo session opens the
same screens with no connection at all, and every write says there is no account instead of offering a
button that would fail. Nothing on screen is invented: when a service fails, the screen says so in
Arabic and the log records it. NOTES.md sections 13, 24, 25 and 27 say what is verified and what is
not.
