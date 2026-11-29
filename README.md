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

Needs the .NET 11 SDK and Docker Desktop.

```powershell
docker compose up -d                              # Postgres on localhost:5432
dotnet run --project src/ChipDocs.Api             # http://localhost:5092, applies migrations
dotnet run --project src/ChipDocs.Desktop         # set CHIPDOCS_API_URL to use another server
```

`src/ChipDocs.Api/ChipDocs.Api.http` has sample requests.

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
- PDF upload and text extraction, documents, notes, errata and summary endpoints.
- History of past versions for summaries and notes.
