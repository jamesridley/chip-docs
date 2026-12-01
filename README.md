# ChipDocs

A team tool for tracking and summarising chip documentation: datasheets, reference manuals,
errata and app notes, with notes and summaries per chip and per document revision.

```
Avalonia desktop app  ──HTTP──▶  ASP.NET Core API  ──▶  Postgres
                                        └──────────▶  PDF files on the server's disk
```

The desktop app never connects to Postgres; only the API has the connection string.

## Projects

| Project | Purpose |
|---|---|
| `src/ChipDocs.Core` | Entities and interfaces (`IFileStore`, `ISummaryGenerator`, `ICurrentUser`) |
| `src/ChipDocs.Data` | EF Core `DbContext`, table configuration and migrations (Npgsql, snake_case names) |
| `src/ChipDocs.Contracts` | Request/response types shared by the API and the desktop app |
| `src/ChipDocs.Api` | Minimal API, local file store, Dockerfile |
| `src/ChipDocs.Desktop` | Avalonia 12 app (MVVM with CommunityToolkit.Mvvm) |
| `tests/ChipDocs.Tests` | xUnit; API and schema tests run against a real Postgres via Testcontainers |

## Running locally

Needs the .NET 11 SDK and Docker Desktop. The desktop app only works while the API is running, and the API needs Postgres.
One script starts everything in order:

```powershell
.\dev               # Docker → Postgres → API (http://localhost:5092) → desktop app
.\dev -NoDesktop    # Postgres and the API only, e.g. when you run the app from your IDE
```

`dev.cmd` runs `dev.ps1` with `-ExecutionPolicy Bypass` for that one process, so it works on machines
that only allow signed scripts, and it changes no settings.

Press Ctrl+C to stop the API. Postgres keeps running until `docker compose down`.
To point the desktop app at another server, set `CHIPDOCS_API_URL`.

To do it by hand instead:

```powershell
docker compose up -d                              # Postgres on localhost:5432
dotnet run --project src/ChipDocs.Api             # applies migrations on startup
dotnet run --project src/ChipDocs.Desktop
```

`src/ChipDocs.Api/ChipDocs.Api.http` has sample requests.

## Adding chips

The desktop app is laid out like a reference manager: library and manufacturers on the left, a sortable
chip table in the middle, and the selected chip's details and documents on the right.

- **Drop a datasheet PDF** anywhere on the window, or use **Add chip → Import datasheet PDF…**.
  The API reads the PDF and fills in the Add chip dialog: part number (other candidates appear as
  clickable suggestions), manufacturer, family, document title, type, doc number and revision. Check the
  details and press **Add chip**. The PDF's text is stored page by page for search.
- **Add chip → Enter details manually…** adds a chip without a document.
- `ChipDocs.Desktop.exe path\to\datasheet.pdf` opens the dialog for that file, so the app also works with Open with.
- If the same PDF is already in the library, the new chip shares that document instead of storing a copy.

Detection is heuristic. It looks at the title (the largest text on page 1), the PDF's properties and the
first three pages, and knows common manufacturer names. Unknown makers are taken from the copyright line.
Tests cover the cases in `DatasheetMetadataDetectorTests`.

## Team server

```powershell
copy .env.example .env      # then set a real POSTGRES_PASSWORD
docker compose --profile server up -d --build     # Postgres + API on port 8080
```

Back up the `pgdata` and `files` volumes together, because the database stores paths into the file store.

## Database changes

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project src/ChipDocs.Data --startup-project src/ChipDocs.Api --output-dir Migrations
```

## Tests

```powershell
dotnet test
```

The `LocalFileStoreTests` run without Docker. Everything else starts a `postgres:18` container.

## Built into the schema

- **Row versions:** every editable table uses Postgres `xmin`. A save based on stale data throws instead of overwriting.
- **Audit columns:** `created_at/by` and `updated_at/by` are filled by `AuditInterceptor`. They stay empty until sign-in is added.
- **Full-text search:** `document_pages.search_vector` is a generated `tsvector` with a GIN index. Text is stored per page so hits and AI summaries can cite page numbers.
- **Part-number search:** a trigram (`pg_trgm`) index on `chips.part_number`, so `ILIKE '%f407%'` stays fast.
- **Duplicate files:** `document_revisions.sha256` is unique, and files are stored under their hash.
- **Current revision:** at most one current revision per document, enforced by a partial unique index.
- **AI summaries:** each summary records `source`, `model` and `reviewed_by/at`. An AI summary isn't trusted until someone reviews it.

## Decisions so far

- Used by a team → the API sits between the app and the database.
- AI summaries later → `ISummaryGenerator` exists but has no implementation yet. It will run on the server.
- PDFs on the API server's local disk for now → `LocalFileStore`, which can be swapped for blob storage.
- No linking of chips to boards/products for now.

## Not built yet

- Sign-in and roles. Still to decide: Microsoft Entra ID, or ASP.NET Core Identity accounts.
- HTTPS on the API (terminate TLS at a reverse proxy or configure Kestrel).
- Editing or deleting chips, adding more documents to an existing chip, and switching a document's current revision.
- Full-text search in the app. Page text is stored and indexed, but the search box only matches part numbers so far.
- Notes, errata and summary endpoints.
- History of past versions for summaries and notes.
