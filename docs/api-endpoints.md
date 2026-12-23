# What this app sends to GitHub, and where each fact came from

WP1 and WP2 were written against GitHub's own documentation. This file lists every address, field and
header the code uses, with the page each one was read from, so a later change can be checked against the
same source instead of against memory.

Rules that follow from the docs and are enforced in code:

- **No client secret.** The device flow does not need one, and a desktop app must never carry one.
- **`User-Agent` on every request.** "All API requests must include a valid User-Agent header."
- **`X-GitHub-Api-Version` is stated**, not left to the default, so a new API version cannot change the
  app's behaviour silently.
- **Reads are conditional** (`If-None-Match`): a 304 does not count against the primary rate limit.
- **Writes are never retried**, and neither are GraphQL mutations.
- **Rate limits come from headers** (`x-ratelimit-limit`, `-remaining`, `-reset`, `-resource`,
  `retry-after`), never from a request of the app's own.

## Sign-in (github.com)

| Call | What the app sends | What it reads | Source |
| --- | --- | --- | --- |
| `POST https://github.com/login/device/code` | `client_id`, `scope` (space-delimited), `Accept: application/json` | `device_code`, `user_code`, `verification_uri`, `expires_in` (900), `interval` (5) | https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-1-app-requests-the-device-and-user-verification-codes-from-github |
| `POST https://github.com/login/oauth/access_token` | `client_id`, `device_code`, `grant_type=urn:ietf:params:oauth:grant-type:device_code` | `access_token`, `token_type`, `scope`, `expires_in`, `refresh_token`, `refresh_token_expires_in` | https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-3-app-polls-github-to-check-if-the-user-authorized-the-device |
| `POST https://github.com/login/oauth/access_token` | `client_id`, `grant_type=refresh_token`, `refresh_token` (no secret: the token came from the device flow) | a new access token and a new refresh token | https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#refreshing-an-access-token-with-a-refresh-token |
| `https://github.com/login/device` | shown to the user, never called by the app | — | https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#step-2-prompt-the-user-to-enter-the-user-code-in-a-browser |

Device-flow error codes the app handles, each with its own behaviour: `authorization_pending` (keep
polling), `slow_down` (interval plus five seconds, GitHub also sends the new `interval`),
`expired_token` (report expired and start again), `access_denied`, `incorrect_device_code`,
`unsupported_grant_type`, and `incorrect_client_credentials` / `device_flow_disabled` (both are
app-registration problems, reported as `NotConfigured`).
https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#error-codes-for-the-device-flow

Expiring tokens and the `offline_access` scope:
https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#expiring-access-tokens
https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#opting-in-to-expiring-tokens-at-runtime

## REST (api.github.com)

| Call | Fields read | Source |
| --- | --- | --- |
| `GET /user` | `login`, `id`, `name`, `avatar_url`, `public_repos`, `total_private_repos`; statuses 200, 401, 403; the `x-oauth-scopes` header | https://docs.github.com/en/rest/users/users#get-the-authenticated-user |

Headers: `Accept: application/vnd.github+json`, `X-GitHub-Api-Version: 2026-03-10` (the version the
versions page lists as current; a request without the header falls back to 2022-11-28),
`User-Agent: GhNvda`, `Authorization: Bearer <token>`.
https://docs.github.com/en/rest/using-the-rest-api/getting-started-with-the-rest-api#user-agent
https://docs.github.com/en/rest/about-the-rest-api/api-versions#specifying-an-api-version

Rate limits: the `x-ratelimit-*` headers, 403/429 with `retry-after`, the secondary-limit rules (wait a
minute when no header says otherwise, back off exponentially, give up after a few attempts).
https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api#exceeding-the-rate-limit
https://docs.github.com/en/rest/using-the-rest-api/best-practices-for-using-the-rest-api#handle-rate-limit-errors-appropriately

Conditional requests: `etag` and `If-None-Match`, and a 304 not counting against the primary limit.
https://docs.github.com/en/rest/using-the-rest-api/best-practices-for-using-the-rest-api#use-conditional-requests

## GraphQL (api.github.com/graphql)

`POST` with a JSON body of `{ "query": ..., "variables": ... }`. Failures arrive inside a 200 body as an
`errors` array beside optional partial `data`.
https://docs.github.com/en/graphql/guides/forming-calls-with-graphql#communicating-with-graphql

| Query | Fields | Source |
| --- | --- | --- |
| `viewer { repositories(first, after, affiliations, orderBy) }` | `totalCount`, `pageInfo { hasNextPage endCursor }`, and per node `databaseId`, `name`, `owner { login }`, `description`, `isPrivate`, `defaultBranchRef { name }`, `primaryLanguage { name }`, `stargazerCount`, `updatedAt` | https://docs.github.com/en/graphql/reference/objects#user , https://docs.github.com/en/graphql/reference/objects#repository , https://docs.github.com/en/graphql/reference/objects#pageinfo |
| `repository(owner, name)` | the same node fields | https://docs.github.com/en/graphql/reference/objects#repository |
| `repository { issues(first, after, states, orderBy) }` | `totalCount`, `pageInfo`, and per node `number`, `title`, `state`, `author { login }`, `updatedAt`, `labels(first: 10) { nodes { name } }`, `comments { totalCount }` | https://docs.github.com/en/graphql/reference/objects#repository , https://docs.github.com/en/graphql/reference/objects#issue , https://docs.github.com/en/graphql/reference/enums#issuestate , https://docs.github.com/en/graphql/reference/enums#issueorderfield |
| `repository { releases(first, after, orderBy) }` | `totalCount`, `pageInfo`, and per node `tagName`, `name`, `isDraft`, `isPrerelease`, `isLatest`, `publishedAt`, `createdAt`, `author { login }`, `description`, `releaseAssets(first: 100) { totalCount nodes { name size downloadCount url } }` | https://docs.github.com/en/graphql/reference/objects#release , https://docs.github.com/en/graphql/reference/objects#releaseasset , https://docs.github.com/en/graphql/reference/enums#releaseorderfield |
| `repository { release(tagName) }` | the same node fields, for one release | https://docs.github.com/en/graphql/reference/objects#repository |
| `repository { refs(refPrefix: "refs/tags/", first, after, orderBy) }` | `totalCount`, `pageInfo`, and per node `name`, `target { ... on Commit { oid committedDate } }` | https://docs.github.com/en/graphql/reference/objects#ref , https://docs.github.com/en/graphql/reference/enums#reforderfield |

Ordering is `orderBy: { field: UPDATED_AT, direction: DESC }` for repositories,
`{ field: CREATED_AT, direction: DESC }` for releases and `{ field: TAG_COMMIT_DATE, direction: DESC }`
for tags, and the affiliation list is `[OWNER, COLLABORATOR, ORGANIZATION_MEMBER]`.

`Release.isLatest` is read from GitHub rather than worked out here: the app cannot know which release a
repository calls latest without asking, and a guess would put the wrong word on a row.

## Downloading a release file

| Call | What the app sends | What it reads | Source |
| --- | --- | --- | --- |
| `GET https://api.github.com/repos/{owner}/{repo}/releases/assets/{id}` | `Accept: application/octet-stream`, `X-GitHub-Api-Version`, `User-Agent`, `Authorization: Bearer <token>` on the first request only | the file itself: a `200` streamed to disk, or a `302` whose `Location` is fetched without the token | https://docs.github.com/en/rest/releases/assets#get-a-release-asset |

The docs say it plainly: "set the Accept header of the request to application/octet-stream. The API will
either redirect the client to the location, or stream it directly if possible. API clients should handle
both a 200 or 302 response." The downloader follows the redirect itself for that reason, and drops the
token on the way: a redirect leaves `api.github.com` for a storage host, and a token sent there is a
token handed to a party that does not need it.
https://docs.github.com/en/graphql/reference/enums#repositoryorderfield
https://docs.github.com/en/graphql/reference/enums#repositoryaffiliation

**Not documented by GitHub:** the set of `errors[].type` values in a GraphQL failure. The client uses the
type when it is present and falls back to the message, and leaves anything unrecognised as `Unknown`
rather than guessing (see github/docs#22607).

## Actions (REST)

The Actions part of the GraphQL schema has no steps, so the whole Actions surface is REST: runs, jobs,
steps, logs, artifacts and the three actions on a run. Every row below is from GitHub's own page for
these endpoints, and the paths and status codes were checked against the OpenAPI description the docs
are generated from (`github/rest-api-description`, `descriptions/api.github.com`).
https://docs.github.com/en/rest/actions

| Call | What the app sends | What it reads | Source |
| --- | --- | --- | --- |
| `GET /repos/{owner}/{repo}/actions/runs` | `per_page` (capped at 100), `page` | `total_count`, and per run `id`, `name`, `run_number`, `run_attempt`, `head_branch`, `head_sha`, `event`, `status`, `conclusion`, `created_at`, `updated_at` | https://docs.github.com/en/rest/actions/workflow-runs#list-workflow-runs-for-a-repository |
| `GET /repos/{owner}/{repo}/actions/runs/{run_id}` | nothing | the same run fields | https://docs.github.com/en/rest/actions/workflow-runs#get-a-workflow-run |
| `GET /repos/{owner}/{repo}/actions/runs/{run_id}/jobs` | `per_page`, `page`, at most five pages | `total_count`, and per job `id`, `name`, `status`, `conclusion`, `started_at`, `completed_at`, `steps[] { number, name, status, conclusion }` | https://docs.github.com/en/rest/actions/workflow-jobs#list-jobs-for-a-workflow-run |
| `GET /repos/{owner}/{repo}/actions/runs/{run_id}/artifacts` | `per_page` (capped at 100), `page` | `total_count`, and per artifact `id`, `name`, `size_in_bytes`, `expired`, `created_at`, `expires_at`, `archive_download_url` | https://docs.github.com/en/rest/actions/artifacts#list-workflow-run-artifacts |
| `POST /repos/{owner}/{repo}/actions/runs/{run_id}/rerun` | no body | 201 Created with an empty object | https://docs.github.com/en/rest/actions/workflow-runs#re-run-a-workflow |
| `POST /repos/{owner}/{repo}/actions/runs/{run_id}/rerun-failed-jobs` | no body | 201 Created with an empty object | https://docs.github.com/en/rest/actions/workflow-runs#re-run-failed-jobs-from-a-workflow-run |
| `POST /repos/{owner}/{repo}/actions/runs/{run_id}/cancel` | no body | 202 Accepted, or 409 when the run has already finished | https://docs.github.com/en/rest/actions/workflow-runs#cancel-a-workflow-run |
| `GET /repos/{owner}/{repo}/actions/jobs/{job_id}/logs` | the API headers and the token on the first request only | a `302` whose `Location` holds the plain-text log; the redirect is followed without the token | https://docs.github.com/en/rest/actions/workflow-jobs#download-job-logs-for-a-workflow-run |
| `GET /repos/{owner}/{repo}/actions/jobs/{job_id}/steps/{step_number}/logs` | the same | the same, for one step of that job | https://docs.github.com/en/rest/actions/workflow-jobs#download-step-logs-for-a-workflow-run-job |
| `GET /repos/{owner}/{repo}/actions/artifacts/{artifact_id}/zip` | the same; `:archive_format` must be `zip` | a `302` whose `Location` holds the archive, or 410 for an artifact whose life has ended | https://docs.github.com/en/rest/actions/artifacts#download-an-artifact |

Four rules the code follows from those pages:

- **The token goes on the first request only.** A 302 leaves `api.github.com` for a storage host, and a
token sent there is a token handed to a party that does not need it. The same rule as a release file.
- **A step's log is asked for by its own endpoint.** The app does not download the job's log and cut it
up by eye: GitHub documents `.../jobs/{job_id}/steps/{step_number}/logs` for exactly one step, and the
`step_number` is the `number` field the job's `steps` array carries.
- **The links expire in a minute**, which is why nothing is cached: every read of a log or a download of
an artifact asks for a fresh redirect.
- **A log is cut at 256 KB.** The docs put no ceiling on a job log, and a window that holds tens of
megabytes stops answering; the cut is reported in Arabic at the end of the pane instead of being hidden.

**A judgment call, not a documented rule:** the re-run buttons are decided by `RunActionPlanner` rather
than by trying and reading the failure. GitHub documents 201 for both re-runs and 409 for a cancel of a
finished run, but not which states make a re-run legal, so the app offers a re-run only once the run has
finished and offers "re-run the failed jobs" only when the run's own conclusion, or one of its jobs', is
`failure`, `timed_out`, `startup_failure`, `cancelled` or `action_required`.


## Notifications (REST)

The inbox has no GraphQL equivalent, so it is the one list the app reads over REST. Every row below is
from GitHub's own page for these endpoints.
https://docs.github.com/en/rest/activity/notifications

| Call | What the app sends | What it reads |
| --- | --- | --- |
| `GET /notifications` | `all=true` only when the whole inbox is asked for, `per_page` (capped at 50, the documented ceiling), `page` | per row `id`, `unread`, `reason`, `updated_at`, `subject { title, url, type }`, `repository { full_name }`; statuses 200, 304, 401, 403, 422 |
| `PATCH /notifications/threads/{thread_id}` | no body | 205 Reset Content with no body |
| `PUT /notifications` | `{"read": true}` and no `last_read_at` | 202 Accepted or 205 Reset Content |

`last_read_at` is left out on purpose: with it, GitHub leaves anything updated after that moment unread,
which is the opposite of what "mark all as read" says.

The `reason` values the app names in Arabic are the sixteen on that page: assign, author, ci_activity,
comment, invitation, manual, member_feature_requested, mention, review_requested,
security_advisory_credit, security_alert, state_change, subscribed, team_mention, approval_requested and
agent_session_finished.

**Not documented by GitHub:** the set of `subject.type` values. The app names the ones its inbox shows
(Issue, PullRequest, Discussion, Commit, Release, CheckSuite, WorkflowRun, RepositoryInvitation,
RepositoryVulnerabilityAlert, RepositoryDependabotAlertsThread) and calls anything else unknown, rather
than putting an English value on an Arabic-only screen.

**Not documented as a web address:** `subject.url` is the API address. The web address is built from the
repository's documented `html_url` shape (`https://github.com/{owner}/{name}`) plus the path, and only
where the web path is documented and differs: an issue is `/issues/{number}`
(https://docs.github.com/en/rest/issues/issues#get-an-issue), a pull request is `/pull/{number}`
(https://docs.github.com/en/rest/pulls/pulls#get-a-pull-request), a commit is `/commit/{sha}`
(https://docs.github.com/en/rest/commits/commits#get-a-commit). A release carries a numeric id and no tag,
so the releases page is opened instead of a guessed tag.

**Windows notifications.** The toast sends nothing itself: the background poll reads the same
`GET /notifications`, so it costs one request every five minutes while the app is open, and nothing at
all while the switch is off or the app identity is not registered on the machine.

## Writing releases and repositories

Added by the releases-and-repositories write pass. Every row is from GitHub's own page for the endpoint,
and the addresses are the ones the code builds.

| Call | What the app sends | What it reads | Source |
| --- | --- | --- | --- |
| `POST /repos/{owner}/{repo}/releases` | `tag_name` (required), `name`, `body`, `draft`, `prerelease` | the release it created: `id`, `tag_name`, `name`, `body`, `draft`, `prerelease`, `published_at`, `created_at`, `author.login`, `assets[]` | https://docs.github.com/en/rest/releases/releases#create-a-release |
| `PATCH /repos/{owner}/{repo}/releases/{release_id}` | `name`, `body`, `draft`, `prerelease` — and deliberately **no** `tag_name` | the same release fields, updated | https://docs.github.com/en/rest/releases/releases#update-a-release |
| `DELETE /repos/{owner}/{repo}/releases/{release_id}` | no body | `204` with no body; the tag stays in the repository | https://docs.github.com/en/rest/releases/releases#delete-a-release |
| `POST https://uploads.github.com/repos/{owner}/{repo}/releases/{release_id}/assets?name={name}` | the file as raw binary, its `Content-Type` from its extension, `Content-Length` declared, the token | `201` with the asset: `name`, `size`, `download_count`, `url` | https://docs.github.com/en/rest/releases/assets#upload-a-release-asset |
| `POST /user/repos` | `name` (required), `description` (omitted when blank), `private` | the repository: `id`, `name`, `owner.login`, `description`, `private`, `default_branch`, `language`, `stargazers_count`, `updated_at` | https://docs.github.com/en/rest/repos/repos#create-a-repository-for-the-authenticated-user |
| `POST /repos/{owner}/{repo}/forks` | `name` only when the reader chose one; otherwise no body | the fork, in the same shape as a repository; status `202`, because the fork finishes in the background | https://docs.github.com/en/rest/repos/forks#create-a-fork |
| `PATCH /repos/{owner}/{repo}` | `description`, `private` | the repository, in the same shape as above | https://docs.github.com/en/rest/repos/repos#update-a-repository |
| `GET /repos/{owner}/{repo}/topics` | — | `names` | https://docs.github.com/en/rest/repos/repos#get-all-repository-topics |
| `PUT /repos/{owner}/{repo}/topics` | `names` — the whole list, so an empty list removes every topic | `names` | https://docs.github.com/en/rest/repos/repos#replace-all-repository-topics |
| `GET /repos/{owner}/{repo}/collaborators?affiliation=all&per_page=100` | — | per row `login`, `role_name`, `permissions` | https://docs.github.com/en/rest/collaborators/collaborators#list-repository-collaborators |
| `PUT /repos/{owner}/{repo}/collaborators/{username}` | `permission` — one of `pull`, `triage`, `push`, `maintain`, `admin` | `201` when an invitation was created, `204` when the access was set at once; nothing is read from either | https://docs.github.com/en/rest/collaborators/collaborators#add-a-repository-collaborator |
| `DELETE /repos/{owner}/{repo}/collaborators/{username}` | no body | `204` with no body | https://docs.github.com/en/rest/collaborators/collaborators#remove-a-repository-collaborator |

Three things worth stating, because they are easy to get wrong and each one was a decision:

- **The upload host is not the API host.** A release asset is posted to `uploads.github.com`, and a file
  posted to `api.github.com` is a 404 that reads like a permission problem. `GitHubEndpoints.UploadsBaseUrl`
  is the one place that address lives.
- **The tag is never moved by the app.** `PATCH` accepts `tag_name`, and the app does not send it: a tag is
  what a build script and a saved link point at, so moving it is not something a form should do.
- **`private` is the switch, not `visibility`.** `PATCH` accepts both, and sending both invites a reply that
  disagrees with itself on an organization that restricts one of them, so the app sends `private` only.
  The five permission values the form offers are the documented set; a role GitHub reports that is not one of
  them (an organization's custom role) is read from the `permissions` flags beside it, and only when those
  say nothing either does the screen call it unknown, so a Latin role name never reaches an Arabic screen.
## Notifications: the filters, and the thread commands

Added with the notification filters and the three thread commands. All from GitHub's own page for these
endpoints: https://docs.github.com/en/rest/activity/notifications

| Call | What the app sends | What it reads |
| --- | --- | --- |
| `GET /notifications` | `all=true` only for the whole inbox and for the archive, `participating=true` only for the participating filter, `is_done=true` only for the archive, `per_page` (capped at 50), `page` | the same row fields as before, plus `reason`, which is what the three reason filters narrow on |
| `PATCH /notifications/threads/{thread_id}` | no body | 205, no body: one thread marked read |
| `DELETE /notifications/threads/{thread_id}` | no body | 204, no body: one thread marked done, which is GitHub's own archive |
| `DELETE /notifications/threads/{thread_id}/subscription` | no body | 204, no body: the account is unsubscribed from the thread |

**Not documented by GitHub:** any call that marks a thread unread again. The page lists the list, mark as
read, get a thread, mark a thread as read, mark a thread as done, the three subscription calls, the
repository list and the repository mark-as-read. There is no unread, so the app shows that command
disabled with the reason beside it instead of offering a button that would fail.

The three reason filters are narrowed on this side, because the list endpoint has no `reason` parameter:
`mention` and `team_mention` for mentions, `assign` for assignments, `review_requested` for review
requests. A page can therefore arrive with fewer rows than it carried, and the page that decides whether
another one follows is the count GitHub sent, not the count that survived.

## Issues: the edit and the sub-issues

https://docs.github.com/en/rest/issues/issues#update-an-issue

| Call | What the app sends | What it reads |
| --- | --- | --- |
| `PATCH /repos/{owner}/{repo}/issues/{issue_number}` | `title`, `body` (an empty string clears it), `labels` (an empty array removes them all), `assignees` (the same) | `number`, `html_url`, `title`, `labels[].name`, `assignees[].login` — the labels and assignees read back are what GitHub actually applied |

https://docs.github.com/en/rest/issues/sub-issues

| Call | What the app sends | What it reads |
| --- | --- | --- |
| `GET /repos/{owner}/{repo}/issues/{issue_number}/sub_issues` | `per_page` (max 100), `page` | each row `number`, `title`, `state`, `html_url` |
| `GET /repos/{owner}/{repo}/issues/{issue_number}` | — | `id`, the database id the two writes below take |
| `POST /repos/{owner}/{repo}/issues/{issue_number}/sub_issues` | `{"sub_issue_id": <database id>}` | 201 and the child issue |
| `DELETE /repos/{owner}/{repo}/issues/{issue_number}/sub_issue` | `{"sub_issue_id": <database id>}` | 200 and the child issue |

The removal endpoint is the singular `sub_issue` address with the id in the body, which is what GitHub's
own example shows; the listing and the addition use the plural one. The reader types the child's
**number**, so the number is resolved to its database id by a read first, and nothing builds an id from a
pattern.

## Attachments: what is not possible

https://docs.github.com/en/get-started/writing-on-github/working-with-advanced-formatting/attaching-files

GitHub attaches a file in the browser: dropping it into the box uploads it and inserts the anonymized
address. Its REST API has no endpoint that uploads a file to an issue or a comment, and the two requests
that would add one are still open on GitHub's tracker (github/cli#1895, isaacs/github#1133). The app
therefore checks the file, says what GitHub allows (10 MB for an image, 100 MB for a video on a paid
plan, 25 MB for anything else) and builds the Markdown link from the address the reader brings back. It
never uploads the file and never says it did.

## Organizations

https://docs.github.com/en/rest/orgs/orgs

| Call | What it reads |
| --- | --- |
| `GET /user/orgs` | `login`, `id`, `description`; needs `read:org` or `user`, which the app already asks for |
| `GET /orgs/{org}` | `login`, `name`, `description`, `blog`, `location`, `is_verified`, `public_repos`, `public_members`, `created_at` |
| `GET /orgs/{org}/repos?type=all` | `id`, `name`, `owner.login`, `description`, `private`, `default_branch`, `language`, `stargazers_count`, `updated_at` |

## Security alerts

Each list needs the `security_events` scope, which the app already asks for, and answers 403 or 404 when
the repository does not have the feature or the account cannot see it.

| Call | Source |
| --- | --- |
| `GET /repos/{owner}/{repo}/dependabot/alerts?state=&per_page=&page=` | https://docs.github.com/en/rest/dependabot/alerts#list-dependabot-alerts-for-a-repository |
| `GET /repos/{owner}/{repo}/code-scanning/alerts?state=&per_page=&page=` | https://docs.github.com/en/rest/code-scanning/code-scanning#list-code-scanning-alerts-for-a-repository |
| `GET /repos/{owner}/{repo}/secret-scanning/alerts?state=&per_page=&page=` | https://docs.github.com/en/rest/secret-scanning/secret-scanning#list-secret-scanning-alerts-for-a-repository |

Fields read: Dependabot's `number`, `state`, `dependency.package.name`, `dependency.package.ecosystem`,
`dependency.manifest_path`, `security_advisory.summary`, `security_advisory.severity`, `created_at`,
`html_url`; code scanning's `number`, `state`, `rule.id`, `rule.description`, `rule.severity`,
`rule.security_severity_level`, `tool.name`, `most_recent_instance.location.path` and `.start_line`,
`created_at`, `html_url`; secret scanning's `number`, `state`, `secret_type`, `secret_type_display_name`,
`created_at`, `html_url`.

**Deliberately not read:** the `secret` member of a secret scanning alert. The service declares no member
for it, so a found secret cannot reach a screen, the log or a spoken sentence.
