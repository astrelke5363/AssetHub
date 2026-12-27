| | |
|---|---|
| **Document** | 02 — Requirements & Acceptance Criteria |
| **Product** | AssetHub |
| **Owner** | Andrew Strelke |
| **Version** | 0.08 |
| **Date Created** | 2026-09-08 |
| **Date Updated** | 2026-12-26 |
---

## 1. How to read this

Each requirement has an id, a short statement and acceptance criteria (AC). This is an early draft: anything marked *TBD* is not decided yet and will be filled in as the application is built.

| Prefix | Area |
|---|---|
| `AUTH` | Accounts, sessions and access |
| `ASSET` | The asset register and asset lifecycle |
| `CUST` | Custody: check-out and check-in |
| `MAINT` | Maintenance work orders |
| `REF` | Reference data: categories, locations, manufacturers |
| `AUDIT` | The audit trail |
| `DASH` | Dashboard |
| `USER` | User administration |
| `NFR` | Cross-cutting requirements |

---

## 2. Users and roles

Every user signs in and holds one or more roles. The roles are Administrator, AssetManager, Technician and Viewer.

The Administration section shows Reference data and Audit trail to Administrators and AssetManagers, and Users to Administrators only. Hiding a link is a convenience; the API enforces the same rules.

What each role can do beyond this is *TBD*.

---

## 3. Functional requirements

### 3.1 Accounts and access — `AUTH`

**AUTH-01 — Sign in with email and password.**
A user exchanges their email and password for a short-lived access token and a long-lived refresh token.

- **AC** An active user with the correct password gets back an access token, the time the access token expires, a refresh token, and their identity with their roles.
- **AC** A wrong password, an unknown email and a deactivated account all get the same status, error code and message: "Email or password is incorrect." The response must not reveal which one it was.
- **AC** After 5 consecutive failed attempts the account is locked for 15 minutes. Signing in while locked is refused, even with the correct password, with the message "This account is temporarily locked. Try again later." A successful sign-in resets the failure count.
- **AC** The locked response has the same status and error code as a wrong password (`unauthenticated`, section 6); only the message differs. Because of the message, it is the one sign-in failure that reveals the account exists. That is accepted because it appears only after 5 failed attempts and then lasts 15 minutes, which makes it a rate-limited signal rather than a cheap way to find accounts. Unknown emails never lock; every attempt gets the standard wrong-credentials response.
- **AC** A missing email, or one that is not a valid email address, is a validation failure (`validation_failed`) shown under the field, not an authentication failure.
- **AC** No password strength rules are applied at sign-in. Rejecting a short password at sign-in would tell an attacker their guess was not worth trying.
- **AC** A successful sign-in records the time against the user (`LastLoginUtc`) and writes a `LoggedIn` entry to the audit trail with the client IP. Both are written in one transaction with the new refresh token, so either all three land or none does.
- **AC** A signed-out visitor who opens a page is sent to sign-in, and the page they asked for is kept as `returnUrl`.
- **AC** After signing in, the user goes to `returnUrl` if it points to a page inside the app, otherwise to the dashboard. A link to another site, a protocol-relative link (`//host`) and a `javascript:` URL are all ignored, so a crafted link cannot send the user to another site or run script.
- **AC** The sign-in form checks the fields before sending anything, and shows each message under its field: "Enter your email address.", "Enter a valid email address." and "Enter your password." A failed sign-in is shown in an error alert above the button, and an API that cannot be reached shows "Could not reach the AssetHub API. Check that it is running."

**AUTH-02 — Stay signed in.**
The access token is deliberately short-lived; the refresh token carries the session.

- **AC** By default an access token expires 15 minutes after it is issued and a refresh token after 7 days. Both are configuration. The API refuses to start if the token signing key is missing or shorter than 32 characters.
- **AC** Presenting a valid, unexpired, unrevoked refresh token returns a **new** access and refresh token pair. The presented token is marked revoked and records which token replaced it, so each refresh token can be used only once.
- **AC** Presenting a refresh token a second time is refused **and revokes every refresh token the user holds**. Reusing a spent token is treated as theft, not as a mistake: it ends every session the user has, on every device, and is logged as a warning with the client IP.
- **AC** A missing refresh token, an expired one, one belonging to a deactivated user and one that does not exist are all refused with `unauthenticated`.
- **AC** Refresh tokens are stored only as a SHA-256 hash. The plaintext token exists in the response body and nowhere else in the system.
- **AC** The client refreshes the access token before sending a request when the token is within a minute of expiring. If a request still fails with 401, the client refreshes once and retries it. Only one refresh runs at a time, so a page that sends several requests at once does not rotate the token several times, which would look like reuse. If the refresh is refused, the user is sent to sign-in with the current page kept as `returnUrl`.

**AUTH-03 — Sign out.**

- **AC** Sign out is a button in the header, next to the signed-in user's name.
- **AC** Signing out revokes the presented refresh token. Signing out with a token the system does not recognize succeeds silently, because there is nothing to revoke and nothing worth telling the caller.
- **AC** The client always clears its stored tokens and returns to sign-in, even if the sign-out request fails.

**AUTH-04 — Change password.**
*Work in progress.*
A signed-in user changes their own password. It is never possible to change another user's password this way: the user is taken from the access token, not from the request.

- **AC** Only a signed-in user can change a password. Without a valid access token the request is refused with `unauthenticated`.
- **AC** The form asks for the current password, the new password and a confirmation, in a dialog. The confirmation is checked only in the browser ("The passwords don't match"); the API receives the current and new password only.
- **AC** The new password must be 12 to 128 characters with an uppercase letter, a lowercase letter, a digit and a symbol. The form shows a checklist of these rules as the user types; the server remains the authority. A new password that breaks a rule is refused with `validation_failed` on the new-password field.
- **AC** A new password identical to the current one is refused with `validation_failed` on the new-password field: "The new password must be different from the current one."
- **AC** A missing current password is refused with `validation_failed` on the current-password field.
- **AC** A wrong current password is refused with `business_rule_violation` (409), rule `user.password.change_failed`, and Identity's message ("Incorrect password."). The client shows it under the current-password field. It is never `unauthenticated`: the caller is signed in, and a 401 would tell the client to drop the session.
- **AC** A wrong current password does not count toward the sign-in lockout (`AUTH-01`).
- **AC** A successful change returns no content, rotates the user's security stamp, and revokes every refresh token the user holds, including the one in the current browser. Other devices are signed out at their next refresh. Access tokens already issued stay valid until they expire (15 minutes by default), because the API does not look up the user on each request.
- **AC** After a successful change the client signs in again silently with the email and the new password, so the current tab keeps working, and confirms: "Password changed. Other devices have been signed out."
- **AC** The dialog states before submitting: "Changing your password signs you out on every other device. You stay signed in here."

**AUTH-05 — See who I am.**

- **AC** The header shows the signed-in user's full name. Hovering over it shows their roles, separated by commas, or "No roles assigned" if they hold none.

**AUTH-06 — Pages I can't open.**

- **AC** A signed-in user who opens a page their roles don't allow sees "Your account does not have permission to view this page."
- **AC** An address that matches no page shows "Page not found" with a link back to the dashboard.

### 3.2 Asset register and lifecycle — `ASSET`

**ASSET-01 — Register an asset.**

- **AC** An asset records a tag, name, serial number, model, category, location, manufacturer, condition, purchase date, purchase cost, warranty expiry and notes. Which fields are required is *TBD*.
- **AC** The asset tag is unique and cannot be changed after the asset is created.
- **AC** A new asset starts `Available`. Its condition defaults to `Good`.

**ASSET-02 — Edit an asset.**

- **AC** A disposed asset cannot be edited.
- **AC** Two people editing the same asset must not silently overwrite each other. The asset carries a row version for this; the exact behavior is *TBD*.

**ASSET-03 — Find assets.** *TBD.*

**ASSET-04 — Dispose of an asset.**

- **AC** Disposal records a date and a reason.
- **AC** An asset can be disposed of when it is Available, Lost, or UnderMaintenance with no open work order. Disposed is terminal: no further transition and no edit.

**ASSET-05 — Report an asset lost.**

- **AC** An Available, Assigned or UnderMaintenance asset can be reported lost.
- **AC** Reporting an Assigned asset lost closes its open assignment.
- **AC** Reporting an asset lost while its work is in progress cancels that work.

**ASSET-06 — Report a lost asset found.**

- **AC** A found asset returns to `Available`, or to `UnderMaintenance` if it was found `Unserviceable`.

### 3.3 Custody — `CUST`

**CUST-01 — Check an asset out.**

- **AC** Checking out an Available asset opens an assignment and moves the asset to `Assigned`.
- **AC** An asset has at most one open assignment.
- **AC** Overdue is derived, never stored: an open assignment is overdue as soon as its due-back time has passed. A closed assignment is never overdue, and one with no due-back date never is.

**CUST-02 — Check an asset in.**

- **AC** Checking in closes the assignment with the closure reason `Returned` and the condition the asset came back in.
- **AC** An asset returned in any condition other than `Unserviceable` becomes `Available`. An asset returned `Unserviceable` becomes `UnderMaintenance` without a work order.
- **AC** A closed assignment is never reopened and never deleted.

### 3.4 Maintenance — `MAINT`

**MAINT-01 — Schedule work.**

- **AC** A work order has a type, title, description, scheduled date and vendor. It starts `Scheduled`.
- **AC** An asset has at most one open work order (Scheduled or In progress).
- **AC** Rescheduling is done by canceling the order and raising a new one, so the missed date stays visible.
- **AC** Overdue is derived, never stored: Scheduled work is overdue as soon as its scheduled time has passed. Work in progress is never overdue, and neither is work with no scheduled date.

**MAINT-02 — Start work.**

- **AC** Starting moves the asset to `UnderMaintenance`. It is refused while the asset is Assigned or Lost.

**MAINT-03 — Complete work.**

- **AC** Completing records a resolution and moves the asset to `Available`, or leaves it `UnderMaintenance` if the resulting condition is `Unserviceable`.

**MAINT-04 — Cancel work.**

- **AC** Canceling unstarted work never changes the asset's status.
- **AC** Canceling started work returns the asset to service, except that it stays `UnderMaintenance` if it is still `Unserviceable`, and it becomes `Lost` when the cancel comes from reporting the asset lost.

### 3.5 Reference data — `REF`

**REF-01 — Maintain categories, locations and manufacturers.**

- **AC** Each has a name that is unique within its type.
- **AC** A category has a description and a default useful life in months. A location has a building, floor and room. A manufacturer has a support phone, support email and website URL.
- **AC** An entry can be deactivated instead of deleted. *TBD:* what deactivation does.

### 3.6 Audit trail — `AUDIT`

**AUDIT-01 — Changes are recorded.**

- **AC** Each audit entry records the entity, the action, a summary, the changes, who did it (id and name), the correlation id and when it happened.
- **AC** The audit trail is append-only. It has no foreign key to users, so entries survive any change to the user record.

### 3.7 Dashboard — `DASH`

**DASH-01 — Dashboard.**
*Planned; the next slice.* The dashboard is the landing page. It shows four figures, assets by category and two short lists, all from a single API call.

- **AC** Every signed-in user sees the dashboard, whatever their roles. The page makes one request, `GET /api/dashboard/summary`, which returns everything it shows.
- **AC** Four tiles, each with a title, a number, a caption and an icon:

  | Tile | Number | Caption | Icon |
  |---|---|---|---|
  | Total assets | Every asset, disposed ones included | The book value: the total purchase cost of assets that are not disposed, in whole currency units ("$1,658,950 book value") | Inventory box, primary color |
  | Available | Available assets | The number of Assigned assets ("212 checked out") | Check circle, green |
  | Overdue returns | Overdue assignments (`CUST-01`) | "Past their due-back date" | Calendar, red when the number is above zero, otherwise gray |
  | Maintenance due | Overdue work orders (`MAINT-01`) | The number of UnderMaintenance assets ("48 out of service") | Wrench, orange when the number is above zero, otherwise gray |

- **AC** Clicking a tile opens the list behind its number: all assets, available assets, overdue assignments and overdue maintenance. Those lists are built in later slices; until then the link shows "Page not found" (`AUTH-06`).
- **AC** *Assets by category* is a table with the category, its asset count, the total purchase cost and a share bar. Only assets that are not disposed are counted, and only categories with at least one such asset are listed, largest count first. The bars are scaled to the largest category, not to the total, so small categories stay visible. With no assets it shows "No assets recorded yet."
- **AC** *Upcoming maintenance* lists the five open work orders (Scheduled or In progress) with the earliest scheduled dates. Work with no scheduled date sorts first and shows "unscheduled". Each line shows the title, then the asset tag and the date. An overdue work order has a red warning icon and the others a blue clock. Clicking a line opens that asset's maintenance. With none it shows "Nothing scheduled."
- **AC** *Recent check-outs* lists the five most recent assignments by check-out time, open or closed. Each line shows "tag to person", the check-out date and "still out" or "returned". With none it shows "No recent activity."
- **AC** Dates are shown in the browser's local time as "d MMM yyyy" (for example "27 Sep 2026").
- **AC** While the summary loads, the page shows four placeholder tiles. If the request fails it shows the error with a Retry button, and if the API cannot be reached it shows "Could not reach the AssetHub API."
- **AC** The summary also carries figures the page does not show: the count of assets in each status, the number of disposed assets, and the number of assets whose warranty ends between today and 30 days from today (disposed assets excluded).

### 3.8 User administration — `USER`

**USER-01 — Administrators manage users.**

- **AC** A user has an email, full name, department, active flag and one or more roles.
- **AC** Creating, editing and deactivating users is *TBD*.

---

## 4. Field rules

| Field | Rule |
|---|---|
| Email (sign-in) | Required; a valid email address, at most 200 characters |
| Password (sign-in) | Required; no strength rules |
| Current password (change password) | Required |
| New password | 12–128 characters, with an uppercase letter, a lowercase letter, a digit and a symbol; different from the current password |
| Confirm new password | Must match the new password; checked in the browser only |
| Asset tag | Unique; cannot be changed |
| Reference data name | Unique within its type |
| Everything else | *TBD* |

---

## 5. Cross-cutting requirements — `NFR`

**NFR-01 — Concurrency.**

- **AC** A rule that must hold when two requests arrive at once is backed by the database (a
  constraint or unique index), not only by an application check. For example, the asset tag is checked first so the error can name it, but the unique index is what guarantees it. See `rule-validation-tiers-diagram.png`.

**NFR-06 — The schema is versioned and applied deterministically.**

- **AC** Schema changes are numbered SQL scripts. Each runs once, in name order, and the database records which have run, so running the migration again changes nothing.
- **AC** Migration is a separate job that runs to completion before the API starts. The API never migrates at startup, where two instances starting together would race each other.
- **AC** The migration creates the database if it does not exist, and waits for SQL Server to accept connections rather than failing on the first attempt.
- **AC** The four roles are seeded by a migration script with fixed ids. Running it again neither duplicates nor changes them.
- **AC** The initial administrator is created at API startup, not by a script, because only Identity can produce a valid password hash. When no user has the configured administrator email, startup creates one named "System Administrator", in the Administrator role, with the configured password, and logs a warning to change that password. When the email already exists, startup changes nothing.
- **AC** Seeding at startup is off in the base configuration, which holds no administrator password, and is turned on per environment. If seeding is on and the administrator has to be created but no password is configured, the API refuses to start and names the missing setting.
- **AC** The dashboard slice builds the tables it reads: categories, locations, manufacturers, assets, assignments and maintenance records. Baseline reference data (ten categories, ten locations and a set of manufacturers) is seeded by a migration script. Each row is inserted only if its name is not already there, so running the script again adds nothing.
- **AC** Demo data is optional and created at API startup. It is off in the base configuration and turned on per environment with `Seeding:DemoData`. It adds one user for each role other than Administrator (an AssetManager, a Technician and a Viewer), all with the password in `Seeding:DemoUserPassword`. It also adds 15 assets, two open check-outs (one of them overdue) and three scheduled work orders (one of them overdue). A demo user is skipped if their email already exists. The assets and activity are added only if the first demo asset is not there yet, so a restart adds nothing.

Everything else is *TBD*.

---

## 6. Error contract

Every failure the API raises itself comes back as `application/problem+json` carrying a stable `errorCode`. Clients switch on the code; they never parse the message.

Two failures are raised by the framework before any API code runs, and are sent as `application/json` with no `errorCode`: a 400 for a request body that is missing or is not valid JSON, and a 415 for a body that is not `application/json`. The API contract documents both.

Every failure also carries a `correlationId`. It is the same id the API returns in the `X-Correlation-ID` response header, writes on every log line for the request, and stores on audit entries, so a reported error can be traced to its request.

| `errorCode` | Status | Raised when |
|---|---|---|
| `validation_failed` | 400 | Field-level rules failed. The body carries each failing field's messages. |
| `unauthenticated` | 401 | Wrong credentials, sign-in during a lockout (`AUTH-01`), a refresh token that is missing, invalid, expired or already used, or a missing or invalid access token |
| `business_rule_violation` | 409 | The request is well-formed but breaks a rule. The body names the rule in a `rule` extension. So far: a wrong current password when changing a password (`user.password.change_failed`, `AUTH-04`) |
| `unexpected_error` | 500 | A defect. The message is generic, quotes the correlation id, and never contains a stack trace or SQL. |

Further codes are *TBD* and will be added as the endpoints that raise them are built.

---

## 7. Traceability

Each requirement lists the automated tests that cover it. A criterion with no automated test says so.

| Level | Meaning |
|---|---|
| **U** | Unit test with no database: `AuthService` with substituted dependencies, or a validator (`tests/AssetHub.UnitTests`) |
| **I** | Integration test through the HTTP API against a real SQL Server started in Docker, with the production migration scripts applied (`tests/AssetHub.IntegrationTests`) |

### AUTH-01: Sign in
- Valid credentials return a token pair and the user with their roles. (U, I)
- An unknown email is refused with the generic message. (U, I)
- A wrong password is refused with the same message and counts toward lockout. (U, I)
- A deactivated account is refused with the same message, without checking the password. (U)
- A locked account is refused even with the correct password. (U)
- A successful sign-in resets the failure count. (U)
- A successful sign-in records the login and writes an audit entry in one transaction. (U)
- A malformed sign-in request is a validation failure, not an authentication failure. (I)
- An email is required, must be well-formed, and is at most 200 characters; a password is required. (U)
- Sign-in does not apply the password policy. (U)
- *Not automated:* the lockout lifting after 15 minutes, the `returnUrl` redirect and its rejection of other sites, and the form's field messages. These were checked by a scripted browser run that is not part of the test projects.

### AUTH-02: Stay signed in
- A valid refresh token is exchanged for a new pair and revoked, with its successor recorded. (U)
- A refresh token can be exchanged once and is then dead. (I)
- Reusing a rotated refresh token revokes every session the user has. (U)
- A missing, unknown, or expired refresh token is refused, and one belonging to a deactivated user is refused. An expired token does not revoke other sessions. (U)
- Only the hash of the refresh token is stored. (U)
- *Not automated:* the API refusing to start without a valid signing key, and the client's proactive refresh, single retry and single-refresh lock.

### AUTH-03: Sign out
- Signing out revokes the presented refresh token. (U, I)
- Signing out with an unknown token, or with no token, succeeds silently. (U)
- *Not automated:* the header button, and the client clearing its tokens when the sign-out request fails.

### Error contract (section 6)
- Every response carries a correlation id. (I)
- A caller-supplied correlation id is honored. (I)
- An unsafe correlation id is replaced rather than echoed. (I)

### NFR-06: Schema versioning and seeding
- *Not automated.* The migrator's exit codes, the re-run being a no-op, the role seed, and the administrator seed with its refusals to start were checked by a manual end-to-end run against LocalDB.

### AUTH-04: Change password (work in progress, not yet written)
- Without an access token the request is refused with 401 `unauthenticated`. (I)
- A missing current password, a new password that breaks the policy, and a new password equal to the current one are each refused with 400 `validation_failed` on the right field. (U)
- A wrong current password is refused with 409 `business_rule_violation`, rule `user.password.change_failed`, and the password is unchanged. (U, I)
- A successful change returns 204, revokes every refresh token the user holds, and the old password no longer signs in while the new one does. (U, I)

### DASH-01: Dashboard (planned)
- The summary reflects the database: it counts assets, its status and category breakdowns are not empty, and the seeded overdue assignment and overdue work order are counted. (I)
- *Not automated:* the tiles and their links, the category table, the two lists, the empty states, and the loading and error states.

AUTH-05 and AUTH-06 have no automated tests yet.

---

## 8. Open questions

1. What can each non-Administrator role do?
2. Which asset fields are required, and what are their length limits?
3. What does deactivating reference data change for existing assets?
4. Where is the change-password dialog opened from? The header has the user's name and a sign-out button but no user menu (`AUTH-03`, `AUTH-05`).
5. Should a wrong current password count toward the sign-in lockout? As specified it does not (`AUTH-04`), so someone holding a stolen access token can guess the current password for as long as the token lasts.
