# A route needs a signed-in user unless it says otherwise

Status: accepted (decided on #1301)

## Decision

- **The fallback policy is the default policy** (`AddAuthorizationPolicies`): a route that declares no requirement needs a signed-in user, the password-change gate included.
- **A route reachable signed out says so** with `AllowAnonymous`: health, sign-in, refresh, registration and the Development OpenAPI document.
- **A request no route matched is answered before authentication** (`UseUnroutedAnswers`, after `UseUi`): routing's own `405` and `415`, otherwise a `404`. The UI's files and its `index.html` fallback are answered earlier by `UseUi`.

## Why

- A route that forgets its requirement fails closed, as a `401`, instead of open.
- The fallback applies to every endpoint without authorize data, routing's rejection endpoints and a miss included, so without the early answer a signed-out caller would see `401` where the path or method is simply wrong.

## Rejected

- **A group convention** (`RequireUser` on `/api/v1`, `AllowAnonymous` on each exception): a route mapped outside the group would still be open.
- **Accepting the `401`s:** a wrong path or method signed out would read as a sign-in problem.

## Consequences

- A new signed-out route needs `AllowAnonymous`; without it, it answers `401`.
- A test host that maps routes outside `MapApiEndpoints` keeps `Program`'s order: `UseUnroutedAnswers` before `UseAuthentication` and `UseAuthorization`.
