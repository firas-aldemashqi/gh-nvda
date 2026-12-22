# GhNvda — عميل GitHub لسطح المكتب، عربي بالكامل، مع NVDA

A Windows desktop GitHub client: Arabic only, right-to-left, and every control reachable and announced by
NVDA. C# with WPF on .NET 10 LTS.

This tree is the app: the solution layout, the frozen contracts every work package builds against, the
app shell with its five regions, the accessible controls the screens are built from, the sign-in screen
wired to the real OAuth device flow and the DPAPI token store, the API client with its retries and rate
limits, the repository list, the issue list and the issue detail, an in-app error log, our own
installer, and the tests that hold the Arabic catalog, the Latin digits, the diff formatter, the paging
and the install path rules in place.

- **Build and run:** `BUILD.md` (Arabic and English). Short version: `build.cmd`, then `run.cmd`.
- **Installer:** `BUILD.md`, section "Installer". `C:\Program Files\GhNvda`, shortcuts, uninstall entry.
- **Decisions and what is next:** `NOTES.md`.
- **Accessibility tree the code aims at:** `docs/uia-tree-shell.md`.
- **Strings:** `Resources/strings.ar.json` is the only file with visible text. After editing it run
  `python tools/generate-ar.py` and build. Never put Arabic text in code.

Current state: it compiles with zero warnings and 148 tests pass. A signed-in account opens its
repositories and their issues from GitHub, and the demo session opens the same screens with no
connection at all. Nothing on screen is invented: when a service fails, the screen says so in Arabic and
the log records it. NOTES.md section 13 says what is verified and what is not.
