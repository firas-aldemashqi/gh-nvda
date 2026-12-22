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

Ordering is `orderBy: { field: UPDATED_AT, direction: DESC }`, and the affiliation list is
`[OWNER, COLLABORATOR, ORGANIZATION_MEMBER]`.
https://docs.github.com/en/graphql/reference/enums#repositoryorderfield
https://docs.github.com/en/graphql/reference/enums#repositoryaffiliation

**Not documented by GitHub:** the set of `errors[].type` values in a GraphQL failure. The client uses the
type when it is present and falls back to the message, and leaves anything unrecognised as `Unknown`
rather than guessing (see github/docs#22607).
