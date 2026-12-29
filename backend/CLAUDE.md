# Backend conventions

ASP.NET Core Web API on .NET 10. The SDK is pinned in `global.json`, and the settings shared by
every project (net10.0, nullable, implicit usings, warnings as errors) are in
`Directory.Build.props`.

## Projects and dependencies
- `SorterHome.Domain`: pure rules. No NuGet packages and no project references.
- `SorterHome.Infrastructure`: database and photos. It may reference Domain, never Api.
- `SorterHome.Api`: controllers and the registration of every service (`Program.cs`). It may
  reference Domain and Infrastructure.
- `SorterHome.Tests`: the only test project. It references Api.
- Never add a reference that points the other way.

## Code
- Inside each project the code is organized in folders by feature (`Rooms`, `Containers`,
  `Items`, `Health`), not by kind (no `Controllers/` or `Services/` folders).
- Endpoints are controllers (`[ApiController]`, `ControllerBase`) with routes under `api/`.
  No Minimal API.
- Nullable reference types are on: fix a possible null, never hide it with `!`.
- Asynchronous methods receive a `CancellationToken` and pass it on.

## API
- Routes under `api/` in a controller of the feature folder. DTOs are `record` types in Api,
  one per file (`<Action><Entity>Request`, `<Entity>Response`); entities and `household_id` are
  never exposed.
- Rules live in Domain and return `ValidationError`s (`Result<T>` when creating, a list when
  updating); they never throw for invalid input and change nothing when they fail. No
  DataAnnotations on DTOs; DTO fields are nullable so a missing field gets its Domain message.
- The API changes entities only through their Domain methods (`Create` and `Update`). The setters
  are public only for EF Core and the database tests.
- Domain errors become a 400 `ValidationProblemDetails` (RFC 9457) with
  `this.ValidationProblem(errors)` (`Api/Validation`); the keys are the JSON names in camelCase.
  JSON that cannot be read gets ASP.NET's own 400, with the JSON path as key (`$.widthMm`) and a
  generic message. Numbers must be JSON numbers (strict number handling); unknown fields are
  ignored.
- The errors of an entry of a list in the body have the index of the entry in their key:
  `list[index].field` (`containers[1].xMm`). Domain writes `Containers[1].XMm` and the key is
  converted to camelCase piece by piece (split by `.`).
- Compare lengths that come from the client with a subtraction (`x <= width - footprint`), never
  by adding them (`x + footprint <= width`): the sum of two ints can overflow.
- Item texts follow the frontend's JavaScript rules through `Domain/Items/JsText.cs`, never .NET's
  own `Trim()`, `char.IsWhiteSpace` or `ToLowerInvariant`: JavaScript sees U+FEFF as a space and
  U+0085 as not a space (.NET does the opposite), lowers a final Σ to ς, lowers İ (U+0130) to i plus
  U+0307, and keeps a lone surrogate in `normalize('NFD')` (.NET throws). `JsTextTests` compares each
  case with results produced by the frontend's code in Node. Known remaining differences: the
  Unicode version of the runtime (a character added to Unicode after one of them) and the
  case-ignorable characters of the final sigma, which `JsText` approximates (marks, format
  characters, modifier letters and symbols, apostrophes and points). Room and container names still
  use .NET's `Trim()` (steps 5.3 and 5.4a), so they differ from the frontend on U+FEFF and U+0085.
- Status codes: 200 when reading and for PUT (with the saved resource), 201 with `Location` for
  POST, 204 with no body for DELETE, 400 for validation, 404 for an id that does not exist or
  belongs to another household, 415 for a body that is not JSON. A `DbUpdateConcurrencyException`
  while saving (the row was deleted meanwhile) is a 404.
- Controllers use `SorterHomeDbContext` directly while they stay thin; move the logic to a
  service only when it grows.
- Counts are computed by the database in the same query (a projection), never by loading rows.
- Every action declares its `ProducesResponseType`s, so the OpenAPI document is accurate.
- When the database is down, the data endpoints answer a generic 500 while `/api/health`
  answers 503 (a nicer 503 for the data endpoints is not in scope). The search and the categories
  answer 503 with `Retry-After` until the search keys are ready (see Database).
- The search (`GET /api/items`) is the only paginated list (`offset`, `limit` up to 100, with the
  `total`); the other lists stay without pagination.

## Database
- PostgreSQL 18 through Entity Framework Core 10 (Npgsql). The local database runs in Docker
  Compose (`docker-compose.yml`, service `db`).
- The image tag `postgres:18` lives in two places: `docker-compose.yml` and
  `PostgresServer.Image` in `SorterHome.Tests`. Change both together.
- Tables are plural and every name is snake_case (`rooms`, `width_mm`), by EFCore.NamingConventions.
- Ids are uuid version 7 created by the application (`Guid.CreateVersion7()`), never by the
  database or EF (`ValueGeneratedNever`).
- Lengths are integer millimeters. `description` and `category` are `''` when empty, never null.
- Entities are plain classes in Domain. The mapping is in `IEntityTypeConfiguration` classes in
  Infrastructure, one per feature folder; never EF attributes in Domain.
- CHECK constraints only for rules of a single row (their SQL uses the snake_case names). Rules
  that need other rows or other tables live in Domain.
- Every query is limited to the current household by the named query filter
  `SorterHomeDbContext.HouseholdFilter` on rooms, containers and items. Never use
  `IgnoreQueryFilters()` without saying so.
- The `position` of a new item is max + 1 in its container, read after locking the container, so
  two inserts never collide on the unique index. Deleting an item leaves a gap; nothing is
  renumbered.
- Every write that depends on the size of a room or on its containers (POST and PUT of a
  container, the layout, PUT of a room) locks the room row first (`LockRoomAsync` or
  `LockRoomOfContainerAsync` in `Infrastructure/Rooms/RoomLocks.cs`), inside a transaction
  (`BeginTransactionAsync`), and commits after `SaveChangesAsync`.
- Every write of an item that reads before it writes (POST, PUT, take-out, put-back, use-inside,
  use-out) locks the row of its container in the same way (`LockContainerAsync` or
  `LockContainerOfItemAsync` in `Infrastructure/Containers/ContainerLocks.cs`). It never locks the
  room, so the locks are always taken in the same order (room, then container).
- The search fields of an item (`name_key`, `description_key`, `category_key`, `has_default_name`,
  `search_keys_version`) are computed only in `SorterHomeDbContext.SaveChanges` (`SearchKeys.Apply`).
  Never write items with `ExecuteUpdate` or plain SQL in the application: those writes skip it.
  When `TextKey`, `JsText` or `ItemNames.IsDefault` change, raise `SearchKeys.CurrentVersion`.
- When the API starts, `SearchKeysBackfill` (Api/Items) fills the rows with an older
  `search_keys_version` in the background (`ItemSearchKeys.UpdateStaleAsync`, which uses
  `IgnoreQueryFilters()` on purpose: it maintains every household). It updates a row only if its
  texts did not change since it read them, retries with a growing delay while the database cannot
  be reached, and never stops the API. Its SQL is tagged `-- search keys backfill`.
- Names are ordered with the ICU collation `natural` and categories with `category_order`, declared
  in the model (`HasCollation`) and created by the migration, never sorted in .NET: the order must
  not depend on the globalization mode of .NET. `natural` is an SQL keyword, so EF writes it quoted.
- Text in C# (`JsText.NormalizeNfd`) needs ICU: in .NET's invariant globalization mode
  `Normalize(FormD)` does not split the accents and `TextKey` would keep them. Never run the API in
  that mode. `Directory.Build.props` sets `InvariantGlobalization` to `false`, but the environment
  variable `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` overrides it (and `AppContext` still reports the
  switch as off), so the first line of `Program.cs` runs `TextNormalizationCheck` (Api/Items): if "é"
  is not split, the API does not start. It never uses the database. The container image of step 5.8
  must include ICU and must not set that variable.

## Migrations
- Create them with the local tool, from `backend/` (`dotnet tool restore` installs it):
  `dotnet ef migrations add <Name> --project SorterHome.Infrastructure --startup-project SorterHome.Api --output-dir Database/Migrations`
- Apply them by hand in development:
  `dotnet ef database update --project SorterHome.Infrastructure --startup-project SorterHome.Api`
- One migration per change of the model, with a descriptive PascalCase name. Never written by
  hand.
- Never edit or delete a migration that is already in `main` or applied outside this machine:
  fix it with a new migration.
- Read the generated `Up` and `Down` before committing, and watch for dropped columns or data.
- The model snapshot is committed with its migration and never edited by hand. If it has a merge
  conflict, recreate the migration.
- A test fails when the model changed and the migration is missing.

## Secrets
- Never put a password in `appsettings*.json` or anywhere in the repository.
- The API reads the connection string `ConnectionStrings:SorterHome`; in development it comes
  from User Secrets (`dotnet user-secrets ... --project SorterHome.Api`).
- Docker reads `POSTGRES_PASSWORD` from `backend/.env` (ignored by git; `.env.example` is the
  model). It is only used when the volume is created for the first time.
- The password of `.env` and the one in the User Secret must be the same. If they differ, the
  API starts but `/api/health` answers 503.

## Tests
- xUnit v3, run by the Microsoft Testing Platform (`global.json`), in `SorterHome.Tests`, with
  folders that mirror the code.
- Endpoints are tested through `SorterHomeApiFactory` (the whole API in memory), which gives the
  API the connection string of the tests; never the plain `WebApplicationFactory<Program>`.
- Database tests run against a real PostgreSQL started by Testcontainers (`PostgresServer`), one
  database per test class. Docker Desktop must be running; the tests fail if it is not.
- One test class per endpoint, in the folder of its feature (`Rooms/GetRoomsTests.cs`, ...).
  `SorterHomeApiFactory.ForHousehold(id)` gives a test its own household, so a list is exact.
- Domain rules get plain unit tests, with no database and no API (`Rooms/RoomTests.cs`,
  `Containers/ContainerTests.cs`).
- The helpers of a feature live next to its tests (`Rooms/RoomsApi.cs`, `Containers/ContainersApi.cs`);
  `Api/SqlCapture` captures the SQL that EF really sends (it leaves out the commands tagged
  `-- search keys backfill`, which belong to no request).
- Rules that exist in the frontend too are tested against results produced by the frontend's own
  code with Node (`JsTextTests`, `ItemNamesTests.IsDefault_matches_the_frontend`,
  `SearchOrderParityTests`, `GetCategoriesTests.Orders_the_categories_like_the_frontend`).
- The background task of the search keys runs in every test API; tests that need it fast or failing
  shorten its waits with `SearchKeysBackfillOptions` (`SearchKeysBackfillStartupTests`).
- A test of a lock holds the lock of a room or a container from another connection
  (`Database/HeldRowLock.cs`: `TakeRoomAsync`, `TakeContainerAsync`), waits until the database shows
  the request waiting for it, and releases it. Never a fixed sleep: the waits poll the database and
  have a generous timeout only to fail instead of hanging.
- Endpoints that share their cases (the four operations of an item) share an abstract test class
  (`Items/ItemOperationTests.cs`), with one sealed class per endpoint in its own file.
- Exotic texts are written as code points (`Items/CodePoints.cs`, "00ED 0301"), never as `\u`
  escapes inside long literals.
- Pass `TestContext.Current.CancellationToken` to every call that accepts a token.
- What depends on how the process starts (the globalization mode) is tested in a child process:
  `TextNormalizationCheckTests` runs `SorterHome.Api.dll` with `dotnet`, on port 0 and with the
  unused connection string, has a timeout to fail instead of hanging, and kills the process tree in a
  `finally`.
