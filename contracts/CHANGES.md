# Contract change requests

`src/GhNvda.Contracts` is frozen. A work package that needs a change writes it here and stops until the
contract owner answers. Removal and renaming are never allowed; adding a member to an interface you own
is allowed with an entry here.

| Date | Package | Change | Why | Status |
| --- | --- | --- | --- | --- |
| 2026-12-22 | WP0 | Initial freeze: models, IGitHubClient, IAuthService, ITokenStore, IAnnouncer, IRepositoryService, IAppSettings, navigation, IScreen, logging, Ar constants, NumberText, DateText, ErrorText | the foundation every later package builds against | accepted |
| 2026-12-22 | WP1 | `GitHubErrorKind.NotConfigured` added | sign-in cannot start without an OAuth client id, and the app registration can reject the device flow; that state needs its own Arabic sentence and must not read as a generic failure | accepted |
| 2026-12-22 | WP1 | `StoredToken.RefreshToken` and `StoredToken.RefreshTokenExpiresAt` added as optional members | GitHub issues expiring access tokens with a refresh token, and newly registered OAuth apps get nothing else from 5 January 2027, so a session has to be renewable without a new sign-in. Existing callers compile unchanged | accepted |
| 2026-12-22 | WP1 | `AuthScopes.PersonalAccount` gains `offline_access` | it is not a permission: it asks GitHub for the refresh token that makes renewal possible | accepted |
| 2026-12-22 | WP1, WP2 | `LogOperations.AuthSignOut`, `ApiGraphQl`, `ApiRestGet`, `ApiRestSend` added, with their Arabic names in `LogOperationNames` | every request the API layer makes is now a log entry the user can read, instead of an anonymous failure | accepted |
| 2026-12-22 | WP3 | `LogOperations.IssueList` and `LogOperations.IssueDetail` added, with their Arabic names in `LogOperationNames` | the two issue screens log under their own ids, so a failure while loading a list and a failure while loading one issue are told apart in the log | accepted |
| 2026-12-22 | merge | No other contract change: the issue domain (`IIssueService`, `IssueDetail`, `IssueQuery`, `IssueSort`, `IssueStateReason`) lives in `GhNvda.Services`, and `IssueSummary` and every other frozen shape are untouched | the merge of WP1/WP2 and WP3/WP6 had to combine both sides' additions without widening the frozen surface; the two sides' entries above are all of it | accepted |
| 2026-12-22 | fix | `Bidi` added to `GhNvda.Contracts.Localization`: the app's direction and UI language as constants, plus `Isolate`/`Strip`/`HasControls` for Latin values inside Arabic sentences | the direction was a literal in one XAML attribute and the language was never set, so nothing could state or test either; a pure type in Contracts is reachable from the tests that run without WPF, and it is the one place a bidi control character may be inserted | accepted |
