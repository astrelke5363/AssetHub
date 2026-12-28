

|||
|-|-|
|**Document**|Architecture \& Design Practices|
|**Product**|AssetHub|
|**Owner**|Andrew Strelke|
|**Version**|0.3|
|**Date Created**|2026-11-03|
|**Date Updated**|2026-12-26|

---

## 1\. Purpose

This document records the architecture planned for AssetHub before the accounts-and-access slice was built: how the solution is layered, which patterns each layer uses, and why. It covers that whole slice: sign-in, refresh, sign-out, change password and the database migrator. Later slices follow the same structure. Section 6.7 plans the next slice, the dashboard.

It sits alongside Requirements (what the system must do) and Data model and API contract (what it stores and exposes). Requirement ids such as `AUTH-02` refer to 02 Requirements.

---

## 2\. System overview

AssetHub has three runtime parts and one deployment step. See SystemOverview.png for a visual flowchart representation of the system overview.

* **Client.** A standalone Blazor WebAssembly app, served as static files. It holds no secrets and makes no security decisions.
* **API.** The only gate. Every rule and permission is enforced here.
* **Database.** SQL Server, reached only through the API.
* **Migrator.** Applies schema scripts as its own step, never as a side effect of the API starting.

---

## 3\. Solution structure

### 3.1 Projects

|Project|Layer|Holds|References|
|-|-|-|-|
|`AssetHub.Domain`|Domain|Entities, role names, enums, `DomainException` and its subclasses|—|
|`AssetHub.Contracts`|Shared|Request and response DTOs, error codes. Shared by the API and the client|Domain|
|`AssetHub.Application`|Application|Use-case services, validators, and the abstractions the services depend on (`IUnitOfWork`, repositories, `ICurrentUser`, `ITokenService`, `IDateTimeProvider`)|Domain, Contracts|
|`AssetHub.Infrastructure`|Infrastructure|Dapper repositories, the database session and unit of work, Identity stores, JWT signing|Application|
|`AssetHub.Api`|Presentation (server)|Controllers, middleware, filters, the exception handler, authentication and authorization setup|Application, Infrastructure|
|`AssetHub.Web`|Presentation (client)|Blazor pages, layouts, the API client and client-side session handling|Contracts|
|`AssetHub.Migrator`|Deployment|DbUp runner and embedded SQL scripts|—|

### 3.2 The dependency rule

The solution follows Clean Architecture: dependencies point inward, toward the business rules. See DependencyRule.png for a visual flowchart representation.



* **The Application layer defines the abstractions; Infrastructure implements them.** This is the Dependency Inversion Principle: `AuthService` depends on `IRefreshTokenRepository`, not on SQL Server. The database, the token format and the clock can each be replaced without touching a service.
* **The Application layer never sees an `IDbConnection` or an `HttpContext`.** Connections and transactions stay in Infrastructure; the current user arrives through `ICurrentUser`.
* **The client references Contracts only.** It cannot reach business logic or the database. The API boundary is the only way in, which keeps the API contract honest.
* **Each class has one reason to change.** For example, `CorrelationIdMiddleware` only assigns ids, `GlobalExceptionHandler` only shapes errors, and `ValidationFilter` only runs validators.

---

## 4\. Presentation layer: client

### 4.1 Blazor WebAssembly and MudBlazor

The client is written in C# with Blazor WebAssembly and runs entirely in the browser; Vision document section 7 records why this hosting model was chosen over Blazor Server. UI components come from **MudBlazor**:

* `MudLayout`, `MudAppBar`, `MudDrawer` and `MudMainContent` structure the shell (`MainLayout`).
* `EmptyLayout` is used before sign-in. It still contains a `MudLayout`, so MudBlazor's spacing and providers behave the same on the sign-in page.
* `App.razor` hosts `MudThemeProvider` (the AssetHub theme), `MudPopoverProvider`, `MudDialogProvider` and `MudSnackbarProvider`.
* Snackbars (toasts) are configured once in `Program.cs`: bottom-right, newest on top, duplicates suppressed and 5 seconds visible.

Routing uses `<Router>` and `<AuthorizeRouteView>` inside `<CascadingAuthenticationState>`. A page marked `[Authorize]` shows `<RedirectToLogin>` to a signed-out visitor, keeping the requested page as `returnUrl` (`AUTH-01`), and a "not authorized" message to a signed-in user without the role (`AUTH-06`).

### 4.2 ApiClient

`ApiClient` is the single place the client talks to the API.

* **One contract on both sides.** Requests and responses are the same `AssetHub.Contracts` types the API uses. Changing a DTO therefore breaks the build instead of producing a null property at runtime, which is most of the value of sharing that project. The cost is tight coupling between client and API, which is acceptable while both ship together. If outside clients ever consume the API, the contract would have to be versioned or kept to additive changes.
* **Errors arrive as exceptions.** A non-success response is unpacked from its ProblemDetails body into an `ApiException` that carries the status, `errorCode`, per-field validation errors and `correlationId`. Pages show `ApiException.Message` and switch on `ErrorCode`; they never parse text.
* **Enums by name.** The JSON options match the API's `JsonStringEnumConverter`, so enums round-trip by name.

### 4.3 AuthorizedHttpHandler

A `DelegatingHandler` on the authenticated `HttpClient` attaches the bearer token to every outgoing request and keeps it fresh.

* **No page or service deals with tokens.** Doing this in a delegating handler means callers simply call the API and either get data or an exception.
* **Two refresh paths.** The token is refreshed:

  * *proactively*, before a request is sent, when it is within a minute of expiring;
  * *reactively*, once, when a request comes back 401.

  The reactive path is needed because a token can be invalidated server-side (a password change, a revoked session) long before its stated expiry (`AUTH-02`, `AUTH-04`).

* **One refresh at a time.** A semaphore lets only one refresh run. A page that fires four calls at once would otherwise attempt four rotations; three of them would look like token reuse and revoke the whole session. A request that waited at the semaphore checks again before refreshing, because another request may already have done it.
* **No recursion.**

  * The refresh call uses a separate named `HttpClient` without this handler. Going through the handler would recurse into it and deadlock on the semaphore.
  * Requests to `/api/auth/*` skip the token logic, except change password, which needs the caller's token.
* **One retry only.** A second 401 after a successful refresh means the problem is not the token. The handler then signs the user out and sends them to sign-in with `returnUrl`, rather than looping.
* **Retries need a copy.** An `HttpRequestMessage` cannot be sent twice, so the handler clones the request, buffering its body, before retrying.

### 4.4 JwtAuthenticationStateProvider

A custom `AuthenticationStateProvider` builds the user's identity from the stored access token. It decodes the JWT payload and maps its short claim names (`sub`, `email`, `name`, `role`) to the claim types `ClaimsPrincipal` expects. It calls `NotifyAuthenticationStateChanged` on sign-in and sign-out so every `AuthorizeView` re-evaluates immediately.

**The claims parsed here drive what the UI shows, and nothing more.** Every decision that matters is made again by the API from the signed token. Editing local storage cannot grant a user a role; it can only show buttons whose requests come back 403. The signature is therefore not checked in the browser: the client has no key and needs none.

### 4.5 TokenStore

`TokenStore` keeps the access token, the refresh token and the access token's expiry in browser local storage, so refreshing the page does not sign the user out.

**This is a deliberate trade-off.**

* **The risk.** Any script running on the origin can read local storage, so the tokens are only as safe as the app's protection against cross-site scripting (XSS).
* **The alternative.** An HttpOnly cookie would hide the tokens from scripts, but it needs the API and the client on the same site and brings CSRF handling with it. Keeping tokens only in memory avoids storage but signs the user out on every page reload.
* **The choice.** For a standalone WebAssembly client talking to a separate API, bearer tokens in storage are the conventional choice. Access tokens are kept short-lived to limit the window.

---

## 5\. Presentation layer: API

### 5.1 ApiControllerBase

Every controller derives from `ApiControllerBase`, which carries `[ApiController]`, `[Authorize]`, the route convention, `application/json`, and the error response types the handler can produce. It also exposes the caller's IP address, honoring `X-Forwarded-For` behind a proxy; that IP is recorded against issued refresh tokens.

**Authentication is opt-out (`[AllowAnonymous]`) rather than opt-in.** This applies the fail-safe defaults principle:

* **Forgetting an attribute leaves an endpoint locked, not open.** The mistake shows up as a 401 during development, not as a silent hole in production.
* **The public surface is easy to list.** Searching for `[AllowAnonymous]` lists every public endpoint; today that is sign-in, refresh and sign-out.

### 5.2 GlobalExceptionHandler

One `IExceptionHandler` serves the whole API, registered with `AddExceptionHandler` and `UseExceptionHandler`.

* **One error shape.** Controllers contain no try/catch. Every error the API raises, expected or not, comes back in the same shape: RFC 9457 `application/problem+json` with `errorCode` and `correlationId` extensions. `AddProblemDetails` and `UseStatusCodePages` give framework-generated errors (unmatched route, wrong method, bad content type, unreadable body) a ProblemDetails body with `correlationId` too, but those carry no `errorCode`. The 400 for a missing or unreadable body and the 415 for a wrong content type are sent as `application/json`, and the API contract documents both.
* **The split that matters: expected outcome or defect.**

  * **A `DomainException` is an expected outcome.** Its message is safe to show a user. It maps to a specific status code: 401 for invalid credentials, 403 forbidden, 404 not found, 409 for duplicate or business-rule conflicts.
  * **Anything else is a defect.** It is logged at Error level with the stack trace and returns a generic message plus the correlation id. Internals never reach the client.
* **Database races become conflicts, not 500s.** A SQL Server unique-index violation becomes a 409. This is what backs `NFR-01`: the application checks first for a friendly message, but the index decides the race.
* **Log level follows meaning.**

  * 5xx responses are logged at Error.
  * 401 and 403 are logged at Warning.
  * Other 4xx responses are logged at Information without a stack trace, so expected rejections do not drown real faults.

### 5.3 ValidationFilter

Request validation uses **FluentValidation**: one `AbstractValidator<T>` per request type, kept apart from the DTOs.

* **Registered globally, so no action has to remember to validate.** Validators are found by assembly scanning (`AddValidatorsFromAssembly`). The filter resolves the validator from each bound argument's runtime type. Adding a new `AbstractValidator<T>` is therefore enough to validate that request type everywhere it is accepted.
* **Failures throw.** A failure throws `ValidationException`, which the global handler turns into a 400 with a per-field error dictionary. Throwing rather than short-circuiting keeps one place responsible for the shape of an error response.
* **Fail fast, at the boundary.** Validators check input shape (required, length, format). Rules that depend on the state of stored data stay in the services and the database.

### 5.4 CorrelationIdMiddleware

The first middleware in the pipeline gives every request a correlation id.

* **It accepts the caller's id only if safe.** It reuses an `X-Correlation-ID` header when the value is at most 64 characters of letters, digits, `-` and `_`. Otherwise it generates a new id.
* **It echoes the id and logs with it.** The id is returned in the response header and pushed onto the Serilog log context, so every log line for the request carries it.

**The id also lands on audit rows.** That is what makes it possible to go from "this row changed" to the exact request and its log trail (`AUDIT-01`).

### 5.5 HttpCurrentUser

`HttpCurrentUser` implements `ICurrentUser` from the request's `ClaimsPrincipal`. It is registered as Scoped, never Singleton, so it cannot carry one request's user into another.

**This is the only place in the codebase that touches `IHttpContextAccessor`.** Services depend on `ICurrentUser`:

* **Tests stay simple.** `ICurrentUser` is trivially substituted in tests.
* **Services work outside a request.** A background job or CLI could supply a different implementation.

Reaching for the HTTP context from a service would tie the business layer to ASP.NET Core. Outside a request the implementation reports an unauthenticated "system" user instead of throwing.

A use case that acts on the caller, such as change password, calls `RequireUserId()`. It returns the id from the token's subject, or throws `InvalidCredentialsException` (401) when there is none. The id never comes from the request body, so a user cannot act on someone else's account.

### 5.6 ConfigureJwtBearerOptions

Bearer-token validation is configured by a class implementing `IConfigureNamedOptions<JwtBearerOptions>`, registered with `ConfigureOptions<>`. It validates issuer, audience, signing key and lifetime. It sets `ClockSkew` to zero so `exp` means what it says, instead of the default five-minute grace. It also flags an expired token in a response header so the client can tell "refresh" apart from "invalid".

**Why a class instead of an `AddJwtBearer(options => ...)` lambda.** The signing key has to be read *after* configuration is fully assembled. Reading it during composition freezes whatever `appsettings.json` held at that moment, which in the integration tests is an empty string. The API would then validate tokens with a different key from the one `JwtTokenService` signs them with, and every authenticated request would come back 401 for no visible reason. Resolving the options lazily, on first use, avoids that ordering bug. The CORS origin list and the database connection string are read the same way (see section 7.7 & 8.3).

### 5.7 Policies

Authorization uses named policies (`assets:read`, `assets:dispose`, `users:manage`, ...) registered in one place with `AddAuthorizationBuilder`.

**Controllers reference a policy name, never a role list.** When "who may dispose of an asset" changes, it changes in one place, not across a dozen `[Authorize(Roles = ...)]` attributes that are easy to update inconsistently. Policy names are constants, so a typo fails at compile time.

---

## 6\. Application and infrastructure layers

### 6.1 Data access: Dapper

Data access uses **Dapper**, a micro-ORM: SQL is written by hand, and Dapper maps parameters and result rows.

||EF Core (full ORM)|Dapper (micro-ORM)|
|-|-|-|
|SQL|Generated from LINQ|Written by hand|
|Change tracking|Built in|None|
|Migrations|Built in|External (DbUp)|
|Overhead|Higher|Close to raw ADO.NET|

Dapper was chosen for:

* **Full control over the SQL.** Constraint-backed rules (`NFR-01`), covering indexes and `STRING_AGG` role lists need it.
* **Low overhead.**

The cost is that Dapper has no session, no change tracker and no migrations.

**Dapper conventions:**

* **Type handlers.** `DateOnly` and `TimeOnly` get type handlers, registered once at startup. Without them they would bind as strings and depend on the server's date format.
* **No underscore matching.** `DefaultTypeMap.MatchNamesWithUnderscores` is turned off. Columns and properties are both PascalCase, and the underscore fallback would hide a misspelled column.
* **Sort columns come from an allow-list.** A column name or `ASC`/`DESC` cannot be a SQL parameter, so injecting a raw sort value would open a SQL-injection hole. `ResolveSortColumn` maps the client's choice to a known column or falls back to a default.

**Entities and Dapper:** `Asset`, `AssetAssignment`, `MaintenanceRecord` and the lookup entities (`Category`, `Location`, `Manufacturer`).

* **Public setters are a deliberate compromise.** Properties have public setters because Dapper materializes these types directly from a reader — there is no proxy or change tracker to hide behind.
* **State transitions only happen through the methods.** Methods such as `Asset.MarkAssigned` make the changes, so every invariant lives in one place and is unit-testable without a database. A rule that fails throws `BusinessRuleViolationException` (section 6.5).
* **The entities know nothing about storage.** They are plain classes with no persistence base class, no mapping attributes and no virtual members. The SQL that loads and saves them lives in the repositories.

### 6.2 Unit of Work: DbSession and IUnitOfWork

The **Unit of Work** pattern makes several repository calls one atomic operation.

* **`IUnitOfWork` (Application)** offers `ExecuteAsync(operation)`: run the delegate in a transaction, commit if it returns, roll back if it throws. With no change tracker to flush, this exists purely to make writes atomic. For example, checking an asset out writes to both `Assets` and `AssetAssignments`, and a partial write would leave the register wrong about who holds what. **The connection and transaction themselves stay in Infrastructure; the application layer never sees an `IDbConnection`.**
* **`DbSession` (Infrastructure) owns the connection and the ambient transaction.** Dapper has no session or change tracker of its own, so something has to own them. Otherwise each repository opens its own connection, and two writes in the same use case cannot be made atomic.

  * **Registered as Scoped.** Every repository and Identity store in a request shares one session. The connection is opened lazily on first use, so a request that never touches the database never pays for one.
  * **Nested calls join the outer transaction.** A service that calls another service joins the outer transaction instead of starting a second one, because SQL Server's nested transactions do not roll back independently. Only the outermost call commits. Any failure rolls back the whole transaction.
  * **Cleanup at the end of the request.** The session is disposed with the request scope. An open transaction at that point is rolled back and logged, and the connection returns to the ADO.NET connection pool.
  * **Broken connections are reopened.** A connection that dropped mid-request (failover, idle timeout) is reopened instead of being handed to Dapper broken.
* See UnitOfWork.png for a sequence diagram representation of this pattern.

### 6.3 DapperRepositoryBase

Every repository derives from `DapperRepositoryBase`, which wraps the scoped session.

**Every repository call must go through `CommandAsync`.** It builds the `CommandDefinition` with the session's current transaction and the cancellation token. A Dapper call that forgets to pass the transaction runs outside it and will not be rolled back. That silent bug is exactly what this base class is meant to make hard to write.

Centralizing command creation also means command timeouts, logging or retry policies can later be changed in one place.

**Repositories are CQRS-lite.** Commands and queries take different paths through the same repository and the same database. There is no separate read store, no event sourcing and no eventual consistency.

* **Commands load and save the entity, so the domain rules on it apply.** `IAssetRepository` returns and accepts an `Asset` (`GetByTagAsync`, `InsertAsync`, `UpdateStatusAsync`), so a status change goes through methods such as `Asset.MarkAssigned` before it is saved (section 6.1).
* **Queries project straight into DTOs.** `IAssignmentRepository.SearchAsync` returns `AssignmentDto` rows, `IMaintenanceRepository.GetUpcomingAsync` returns `MaintenanceSummaryDto` rows, and `IDashboardRepository` fills `DashboardSummaryDto` directly. The SQL joins in the asset tag and name and the user names the screen shows.
* **Why.** Round-tripping a grid of 200 rows (`PagedQuery.MaxPageSize`) through entities only to flatten them again would buy nothing, and the joined lookup names do not belong on the entity.

### 6.4 ASP.NET Core Identity over Dapper

ASP.NET Core Identity provides password hashing, lockout counting and the security stamp through `UserManager<ApplicationUser>`. Its persistence is pluggable through store interfaces.

* **Identity's default store ships against EF Core.** Implementing the store interfaces directly (`DapperUserStore`, `DapperRoleStore`) keeps the whole data layer on one access technology:

  * no second connection;
  * no second migration history;
  * no EF context alongside the Dapper session.

  The stores use the same scoped `DbSession`, so an Identity write and a repository write can share one transaction.

* **Only the interfaces this application actually uses are implemented.** That is user, password, email, security stamp, role and lockout. Claims, logins, two-factor and token stores are left out on purpose. An unimplemented interface is absent rather than present and throwing at runtime: `UserManager` checks for each capability at runtime and skips the ones a store does not offer.
* **Optimistic concurrency.** User updates use Identity's `ConcurrencyStamp`: an update affecting no rows reports a concurrency failure instead of silently overwriting.
* **The password policy is set once.** Lockout: 5 failed attempts, then 15 minutes (`AUTH-01`). New passwords: at least 12 characters with upper, lower, digit and symbol (`AUTH-04`). The same rules are repeated in a FluentValidation validator so the user sees field-level messages before the round trip.

### 6.5 Services and domain exceptions

Use cases live in Application services such as `AuthService`. A service reports an expected failure by throwing a `DomainException` subclass that carries a stable `ErrorCode`. It never returns null or error flags:

* `InvalidCredentialsException`
* `NotFoundException`
* `DuplicateResourceException`
* `BusinessRuleViolationException`
* `ForbiddenOperationException`

The exception travels straight to the global handler. The exception is reserved for outcomes the caller must be told about; it is not used for ordinary control flow inside a service.

### 6.6 Dependency injection lifetimes (API)

|Lifetime|Services|Why|
|-|-|-|
|Scoped|`DbSession`, `IUnitOfWork`, repositories, Identity stores, `IAuditWriter`, `ITokenService`, `ICurrentUser`, `IAuthService`, `IDashboardService`, `DataSeeder`, validators|One instance per request, sharing the request's connection, transaction and user|
|Singleton|`IDateTimeProvider`|Stateless|

### 6.7 The dashboard summary

*Planned; the next slice* (`DASH-01`). The dashboard page makes one request, `GET /api/dashboard/summary`, and the server answers it with as few database round trips as it can.

**Server**

1. **`DashboardController`** derives from `ApiControllerBase` and has one action, `GetSummary`, under the `assets:read` policy. That policy only requires a signed-in user (section 5.7), so every role sees the dashboard. It returns a `DashboardSummaryDto`.
2. **`DashboardService.GetSummaryAsync`** (Application) takes the current time from `IDateTimeProvider` and makes three calls:

   * `IDashboardRepository.GetSummaryAsync(now)` for the counts, totals and breakdowns;
   * `IMaintenanceRepository.GetUpcomingAsync(5)` for the upcoming-maintenance list;
   * `IAssignmentRepository.SearchAsync` for the five most recent assignments, sorted by `AssignedOnUtc`, newest first.

   It copies the two lists into the summary with a `with` expression and returns it.
3. **`DashboardRepository`** (Infrastructure) sends one command with five result sets and reads them with Dapper's `QueryMultipleAsync`:

   * the asset totals: all assets, Available, Assigned, UnderMaintenance and Disposed, the purchase value of assets that are not disposed, and warranties ending within 30 days;
   * overdue assignments: open, with a due-back time before now;
   * overdue maintenance: Scheduled, with a scheduled time before now;
   * the number of assets in each status;
   * the number and value of assets in each category, disposed assets excluded, empty categories left out, largest first.
4. **The two lists come from their own repositories.** `GetUpcomingAsync` returns the open work orders (Scheduled or In progress), earliest scheduled time first, with the asset tag. `SearchAsync` returns a page of assignments with the asset tag and the holder's name. Both belong to the maintenance and assignment repositories because those screens use the same queries later. This slice adds only these two methods.

**Design notes**

* **One round trip for the counts.** Five separate queries would mean five round trips to load one page. One command with several result sets needs one, and the two lists add two more.
* **Every `SUM` is wrapped in `COALESCE`.** Over an empty table `SUM` returns NULL, which Dapper cannot assign to an `int`. Without it a new, empty database would fail the page instead of showing zeros.
* **Overdue is worked out when the page is read.** Nothing stored says "overdue". The query compares due dates with the time the service passes in (`CUST-01`, `MAINT-01`). Passing the time in, instead of using `SYSUTCDATETIME()`, keeps the clock in one place (section 8.4).
* **Status values are parameters.** The query compares `Status` with parameters taken from the `AssetStatus` and `MaintenanceStatus` enums, not with literal numbers.
* **Unscheduled work sorts first.** SQL Server orders NULL before any value, so open work with no scheduled date leads the upcoming list. The page shows it as "unscheduled".
* **The summary carries more than the page shows.** The status breakdown, the disposed count and the warranty count travel in the response but are not displayed.

**Client**

* **`Dashboard.razor`**, at `/`, calls `ApiClient.GetDashboardAsync` once when it opens. It shows four skeleton tiles while loading, and an error alert with a Retry button if the call fails.
* **`StatTile`** is a small component: a paper with the title, number and caption on the left and a large colored icon on the right. A tile given a click handler navigates to its list and shows a pointer cursor.
* **The category bars** are `MudProgressLinear`, each set to its count as a percentage of the largest category's count.
* **The links point at pages later slices build:** `assets`, `assets?status=Available`, `assignments?overdue=true` and `maintenance?overdue=true` from the tiles, and `maintenance?assetId=<id>` from each maintenance line.

**What else the slice brings.** The tables these queries read, the baseline reference data and optional demo data (sections 9.1 and 9.2). Demo data is what gives a new install, and the integration test, something to count.
---

## 7\. Security model

### 7.1 Stateless bearer tokens

The API is stateless. After sign-in, the client sends a signed JWT in `Authorization: Bearer` on every request, and the API checks its signature, issuer, audience and expiry without a database lookup. Any API instance holding the signing key can validate any token, so neither sticky sessions nor a shared session store is needed.

* **Signing.** HMAC-SHA256 with a symmetric key of at least 32 characters. `JwtOptions` is validated when the API starts, so a missing or short key stops the process instead of failing every request (`AUTH-02`). The key comes from configuration secrets and is never committed.
* **Claims.**

  * `sub`, `name`, `email`, one role claim per role, an optional `department`;
  * a unique `jti`;
  * the user's security stamp.
* **Signed, not encrypted.** Anyone holding the token can read it, so it carries no secrets.
* **HTTPS only.** Holding a bearer token is enough to use it.

### 7.2 Short-lived access tokens

**Access tokens are short-lived (15 minutes by default) and stateless; refresh tokens are long-lived (7 days by default), stored only as a hash, and single-use.** Both lifetimes are configuration. Revocation works by refusing the refresh token, not by waiting for an access token to expire, so a leaked access token is useful for minutes, not days.

### 7.3 Refresh token rotation and reuse detection

Each refresh returns a **new** token pair and marks the presented refresh token revoked, recording which token replaced it (RULE-23).

**Presenting a refresh token that has already been rotated is treated as theft.** Every refresh token the user holds is revoked. That logs out both the attacker and the victim, and makes the incident visible as a warning in the logs with the client IP (`AUTH-02`).

The client's single-refresh semaphore exists so that ordinary concurrent requests never trigger this by accident.

* **Generation.** 256 bits from a cryptographically secure random number generator, base64url-encoded.
* **Storage.** Only a SHA-256 hash is stored, so a database dump yields no usable tokens. A plain hash is deliberate, not a slow key-derivation function such as Argon2. Refresh tokens are already 256 random bits, so there is nothing to brute-force, and a slow hash would only add latency to every refresh.
* **Sign-out** revokes the presented refresh token (`AUTH-03`).
* **Change password** revokes every refresh token the user holds and rotates the security stamp. Other devices are therefore signed out at their next refresh (`AUTH-04`, see section 7.8).

### 7.4 Sign-in failures

* **One answer for every failure.** A wrong password, an unknown email and a deactivated account return the same status, error code and message, so responses cannot be used to discover accounts (`AUTH-01`).
* **No strength rules at sign-in.** The validator checks only that the email is present and well-formed and that a password was given. Rejecting a weak password at sign-in would tell an attacker their guess was not worth trying.
* **Lockout.** Lockout is counted by Identity; a successful sign-in resets the count.

### 7.5 Server-side enforcement

The API is the security boundary. It authenticates every request and authorizes it through policies. It validates every input again, and it enforces state transitions and database writes itself. Client-side checks exist only to improve the experience.

### 7.6 Zero-trust client

Whatever the browser holds can be read or changed by its user: the downloaded assemblies, local storage and the decoded JWT. The client therefore:

* holds no secrets and no hidden admin-only data;
* uses `AuthorizeView` and role claims only to hide clutter and dead ends;
* gets sensitive data only from authorized API calls.

### 7.7 CORS

The API allows an explicit list of client origins from configuration, never any origin. The client sends a bearer token, and a wildcard origin together with credentials is a combination browsers refuse, and would be wrong to allow even if they didn't. The correlation-id and token-expired headers are exposed to the client.

### 7.8 Changing a password

*Work in progress.* Change password is the one auth endpoint that needs the caller's access token, so it does not carry `[AllowAnonymous]` (`AUTH-04`).

**Server: `POST /api/auth/change-password`**

1. **The request** carries `currentPassword` and `newPassword` only. The confirmation field is a browser-side check and never reaches the API.
2. **Validation runs first.** `ChangePasswordRequestValidator` requires the current password and applies the password policy to the new one through a shared `PasswordValidator`. It also refuses a new password equal to the current one. Each failure is a 400 `validation_failed` on its field, before the service runs.
3. **`AuthService.ChangePasswordAsync`** takes the user id from `ICurrentUser.RequireUserId()` (section 5.5) and loads the user, so a user can only ever change their own password.
4. **`UserManager.ChangePasswordAsync`** checks the current password, validates the new one against the Identity policy (section 6.4), stores the new hash and rotates the security stamp. If it fails, the service throws `BusinessRuleViolationException` with rule `user.password.change_failed` and Identity's error messages. The handler turns that into a 409 (section 5.2). A wrong current password is the usual cause.
5. **Every refresh token the user holds is revoked** through `IRefreshTokenRepository.RevokeAllForUserAsync`, and the change is logged at Information with the user id. The response is 204 No Content.

**Design notes**

* **A wrong current password is a 409, not a 401.** The caller is authenticated. A 401 would make the client's handler try a refresh and then sign the user out (section 4.3), which is the wrong answer to a typo.
* **A wrong current password does not count toward lockout.** `UserManager.ChangePasswordAsync` does not touch the failed-attempt count. Whether it should is an open question in the requirements.
* **The password update and the token revocation are two writes, not one transaction.** If revocation failed after the password was saved, the password would be changed but other sessions would live until their refresh tokens expired. This is accepted for now; wrapping both in `IUnitOfWork.ExecuteAsync` would close it.
* **Existing access tokens outlive the change.** The security stamp travels in the token, but the API does not compare it on each request (section 7.1, stateless), so an access token already issued stays valid until it expires. The short lifetime bounds that window (section 7.2).

**Client**

* **The dialog** (`Change Password.pdf`) has current, new and confirm fields. A live checklist mirrors the policy, the mismatch message is shown under the confirm field, and a note warns that other devices will be signed out.
* **The call goes through the authenticated `HttpClient`.** `AuthorizedHttpHandler` skips token handling for `/api/auth/*` except this endpoint, so the bearer token is attached and refreshed like any other call (section 4.3).
* **Server errors land on fields.** A 400 is mapped by field name. The 409 is shown under the current-password field.
* **Silent re-sign-in.** On 204 every refresh token is gone, including this browser's, so the client signs in again with the user's email and the new password. It stores the new tokens and shows "Password changed. Other devices have been signed out." The current tab keeps working without a trip to the sign-in page.

---

## 8\. Cross-cutting concerns

### 8.1 Logging

The API logs with **Serilog** using structured message templates (`"User {UserId} signed in from {ClientIp}"`), so properties stay searchable instead of being flattened into text.

* **Bootstrap logger.** It catches failures during startup, before configuration is read.
* **Context on every line.** The log context adds the correlation id to every line. Request logging records method, path, status, duration and, for authenticated requests, the user id.
* **Configured outputs.** Output (console and a rolling daily file kept 14 days) and levels per namespace come from configuration.

### 8.2 Audit trail

Changes are written to an append-only `AuditLog` through `IAuditWriter`.

* **Inside the transaction.** Writes happen inside the same unit of work as the change they describe, so an audit row and its change either both land or neither does.
* **Filled in automatically.** The writer fills in who (from `ICurrentUser`), when (from `IDateTimeProvider`) and the correlation id. It serializes the change payload, truncating oversized payloads rather than failing the change it describes.
* **No foreign key to users** (RULE-21), so entries survive any change to a user record.
* **Sign-in** writes a `LoggedIn` entry.

### 8.3 Configuration

* **Settings and overrides.** Settings come from `appsettings.json`, overridden per environment (`appsettings.Development.json`) and by environment variables.
* **Secrets.** Secrets come from user secrets locally and from a secret store elsewhere; they are never committed.
* **Validated at startup.** Options classes (`JwtOptions`) are bound from configuration and validated when the API starts.
* **The connection string is checked on first use.** It is read when the first `DbSession` is created, not during composition (section 5.6). A missing or blank value then fails with a message naming `ConnectionStrings__AssetHub`. Checking for blank, not only missing, matters because `appsettings.json` ships the key with an empty value to document its shape. With seeding on, the first session is created at startup, so the API still refuses to start.
* **One client build for every environment.** The client reads `ApiBaseUrl` from `wwwroot/appsettings.json`, which the container entry point rewrites. If the value is empty, it falls back to the client's own origin.

### 8.4 Time

Services get the current time from `IDateTimeProvider`, not `DateTime.UtcNow`, so time-dependent rules such as token expiry and lockout can be tested. All stored instants are UTC.

---

## 9\. Database and migrations

### 9.1 AssetHub.Migrator

The schema is applied by a separate console app using **DbUp**. It runs as its own step (its own container, or a CI step), never at API startup, because two API replicas starting together would race to migrate.

* **Scripts are embedded resources.** They are compiled into the migrator assembly, so a migrator build cannot drift from the scripts it was built with.
* **Each script runs once, in order.** DbUp journals every applied script in `dbo.SchemaVersions` and runs each one once, in name order, each in its own transaction. A failed script rolls back alone, and a rerun picks up where it stopped.
* **Scripts are append-only.** A mistake is fixed with a new script, never by editing one that has already run somewhere.
* **The connection comes from outside.** The connection string comes from the `ConnectionStrings__AssetHub` environment variable, or from a `--connection=<value>` argument. The migrator waits up to two minutes for SQL Server to accept connections, polling `master` because the application database may not exist yet, and then creates the database if it does not exist.
* **The exit code is the result.** 0 means the schema is up to date, whether or not scripts ran. A non-zero code means it failed: 1 for no connection string, 2 for SQL Server not available in time, 3 for a failed script, which is named in the output. A container setup or CI step can therefore start the API only after a 0.
* **Scripts for this slice** (04 Data model, Migration sheet):

  * `0001_CreateSchema.sql`: the identity and audit tables.
  * `0002_SeedRoles.sql`: the four roles with fixed ids, written as a `MERGE` so re-running is safe.
* **Scripts planned for the dashboard slice:**

  * `0003_CreateAssetSchema.sql`: the categories, locations, manufacturers, assets, assignments and maintenance records tables, with their keys, indexes, check constraints and defaults. `0001` has already run and scripts are append-only, so these tables come in a new script.
  * `0004_SeedReferenceData.sql`: the baseline categories, locations and manufacturers. Each insert is guarded by `NOT EXISTS` on the name, so re-running adds nothing.
* **The initial administrator account is not a script.** Only Identity can produce a valid password hash, so the API creates that account at startup from secrets when it does not already exist (`NFR-06`).

### 9.2 Seeding at API startup

`DataSeeder` runs once at API startup, in its own DI scope, after the app is built and before it starts taking requests. It creates the account through `UserManager<ApplicationUser>`, so the password is hashed and checked against the password policy exactly as a real user's would be.

**Decision: users are seeded in the application layer, not by a migration script.** This is the usual practice with a framework such as ASP.NET Core Identity, and it keeps schema migrations from depending on how the framework does security.

* **Only Identity can produce a valid password hash.** `UserManager<ApplicationUser>` handles the hashing, the salt and the iteration count. A precomputed hash hard-coded in a script would pin the hash format forever: the database would stay tied to whatever format was current when the script was written.
* **Creating a user is more than an INSERT.** `UserManager` also sets the security stamp, the concurrency stamp and the normalized user name and email, applies the password policy and assigns the role. A script would have to repeat all of that by hand and keep it in step with Identity.
* **Each tool keeps its own job.** The migrator owns structure and static data, which is why the roles, being structural, are seeded by `0002_SeedRoles.sql`. The application owns security rules.
* **No credential in source.** Scripts are compiled into the migrator and kept in source control, so a password or hash in one would be shipped with every build. The seeder reads the password from secrets instead.

The cost is that seeding runs on every start, not once like a journaled script, so it has to be safe to repeat. That is what the bullets below cover.

* **Settings.** The `Seeding` section binds to `SeedOptions`:

  |Setting|Default|Meaning|
  |-|-|-|
  |`Enabled`|`true` in code, `false` in `appsettings.json`|Whether startup seeds at all. Turned on per environment.|
  |`AdminEmail`|`admin@assethub.local`|The administrator's email, which is also their user name.|
  |`AdminPassword`|none|The administrator's password. Never given a default, because a default would become the password on every install. Supplied from user secrets locally, or as `Seeding__AdminPassword` elsewhere.|
  |`DemoData`|`false`|*Planned with the dashboard slice.* Whether startup also creates the demo users, assets and activity.|
  |`DemoUserPassword`|none|*Planned with the dashboard slice.* The password shared by the demo users. Only used when `DemoData` is on.|

* **Idempotent.** The seeder is guarded by an existence check: it looks the email up first and does nothing if the account exists, so it is safe to run on every start and on every replica. If two replicas start at the same moment against a database that has no administrator yet, both can pass the check. The unique index `UX_Users_NormalizedEmail` then rejects the second insert, that replica fails to start, and on restart it finds the account. There is no lock or retry for this case.
* **Fails loudly.** With seeding on, no account for the email and no password configured, the seeder throws and the API does not start. A password that fails the policy stops startup the same way, with Identity's reasons in the message.
* **Visible.** Creating the account is logged at Warning, as a reminder to change the password before the API is exposed.
* **Depends on the migrator.** The Administrator role comes from `0002_SeedRoles.sql`, so the migrator must have run first.

**Demo data** (*planned with the dashboard slice*, `NFR-06`). With `DemoData` on, the seeder runs two more steps after the administrator:

* **Demo users.** One user for each role other than Administrator: an AssetManager, a Technician and a Viewer, created through `UserManager` with `DemoUserPassword`. Each is skipped if their email exists. A user that fails to be created is logged at Error and skipped, so startup carries on.
* **Demo assets and activity.** 15 assets across the seeded categories and locations, then two open check-outs (one already overdue) and three scheduled work orders (one already overdue). The first demo asset's tag is the guard: if it exists, the whole step is skipped. If the reference data is missing, the step logs a warning and is skipped.
* **What it needs.** The asset, assignment and maintenance repositories' insert and lookup methods, the reference-data option lists, and the `Asset`, `AssetAssignment` and `MaintenanceRecord` entities. They arrive with this slice, limited to what the seeder and the dashboard use.

### 9.3 Schema practices

* **GUID keys are non-clustered.** User and role ids are GUIDs. Random GUIDs inserted into a clustered key cause page splits and fragmentation, and widen every non-clustered index. So `Users` is clustered on `(CreatedUtc, Id)`, which keeps inserts appending.
* **Rules that must hold under concurrency are constraints.** That means unique indexes and foreign keys, not only application checks (`NFR-01`, `rule-validation-tiers-diagram.png`).
* **Covering indexes for hot paths.** For example, `IX_RefreshTokens_UserId INCLUDE (RevokedUtc, ExpiresUtc)` lets revoking every token of a user use the index alone.
* **Defaults live in the database.** Where a column has a default (`CreatedUtc`, `IsActive`, `AccessFailedCount`), the database defines it.

---

## 10\. Conventions

* **Target and build settings.** .NET 9 throughout, with nullable reference types and implicit usings enabled. Package versions are managed centrally in `Directory.Packages.props`.
* **Types.** DTOs are `sealed record`s with `init` properties. Services and other classes not designed for inheritance are `sealed`.
* **Async.** Every I/O method is asynchronous and takes a `CancellationToken`, passed down to Dapper and the HTTP client, so a canceled request stops its work.
* **JSON.** Enums travel as names, not numbers, so the API stays readable and renumbering an enum cannot silently change meaning. Null properties are omitted.

