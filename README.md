# GhNvda — عميل GitHub لسطح المكتب، عربي بالكامل، مع NVDA

A Windows desktop GitHub client: Arabic only, right-to-left, and every control reachable and announced by
NVDA. C# with WPF on .NET 10 LTS.

This tree is the app: the solution layout, the frozen contracts every work package builds against, the
app shell with its five regions, the accessible controls the screens are built from, the sign-in screen
wired to the real OAuth device flow and the DPAPI token store, the API client with its retries and rate
limits, the repository list, the issue list and the issue detail, the release list, the release detail
with the download of a release file and the progress a reader can follow, an in-app error log, our own
installer, and the tests that hold the Arabic catalog, the Latin digits, the diff formatter, the paging,
the download path rules and the install path rules in place.

- **Build and run:** `BUILD.md` (Arabic and English). Short version: `build.cmd`, then `run.cmd`.
- **Installer:** `BUILD.md`, section "Installer". `C:\Program Files\GhNvda`, shortcuts, uninstall entry.
- **Decisions and what is next:** `NOTES.md`.
- **Accessibility tree the code aims at:** `docs/uia-tree-shell.md`.
- **Strings:** `Resources/strings.ar.json` is the only file with visible text. After editing it run
  `python tools/generate-ar.py` and build. Never put Arabic text in code.

Current state: it compiles with zero warnings and 441 tests pass. A signed-in account opens its
repositories, their issues, their releases, their code and their workflow runs from GitHub, and can
download a release file with progress a screen reader follows and the path it was saved to spoken at the
end. It also shows the notification inbox, the settings screen and any profile the app links to. The demo session opens the same
screens with no connection at all. Nothing on screen is invented: when a service fails, the screen says
so in Arabic and the log records it. NOTES.md section 13 and section 24 say what is verified and what is
not.
