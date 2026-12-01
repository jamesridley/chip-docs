# Developing ChipDocs

## How it fits together

```
Avalonia desktop app  ──HTTP──▶  ASP.NET Core API  ──▶  Postgres
                                        ├──────────▶  PDF files on the server's disk
                                        └──────────▶  Claude API (AI drafts, optional)
```

The desktop app never connects to Postgres or to Claude. Only the API holds the connection string and the
Anthropic API key.

| Project | Purpose |
|---|---|
| `src/ChipDocs.Core` | Entities and interfaces (`IFileStore`, `INoteSectionGenerator`, `ICurrentUser`) |
| `src/ChipDocs.Data` | EF Core `DbContext`, table configuration and migrations (Npgsql, snake_case names) |
| `src/ChipDocs.Contracts` | Request/response types shared by the API and the app, plus the template Markdown and `[[link]]` parsers |
| `src/ChipDocs.Api` | Minimal API: PDF import and metadata detection, notes and templates, link resolution, AI drafts, local file store |
| `src/ChipDocs.Desktop` | Avalonia 12 app (MVVM with CommunityToolkit.Mvvm; Markdown rendered with Markdig) |
| `tests/ChipDocs.Tests` | xUnit; API and schema tests run against a real Postgres via Testcontainers |

## Running the pieces by hand

`dev.cmd` / `dev.ps1` do this for you on Windows. On other systems, or to run things separately:

```powershell
docker compose up -d                              # Postgres on localhost:5432
dotnet run --project src/ChipDocs.Api             # http://localhost:5092; applies migrations on startup
dotnet run --project src/ChipDocs.Desktop         # CHIPDOCS_API_URL points it elsewhere
```

`src/ChipDocs.Api/ChipDocs.Api.http` has sample requests. In Development, the OpenAPI document is at
`/openapi/v1.json`.

The development database password (`chipdocs_dev`) is only for your own machine: Postgres is bound to
127.0.0.1. Servers read the password from `.env`.

## Configuration

| Setting | Default | Meaning |
|---|---|---|
| `ConnectionStrings:ChipDocs` | (Development: local Docker) | Postgres connection |
| `Database:ApplyMigrationsOnStartup` | Development: true | Run EF migrations when the API starts |
| `Storage:RootPath` | `data/files` | Where uploaded PDFs are stored, by SHA-256 |
| `Ai:ApiKey` | none | Anthropic key; `ANTHROPIC_API_KEY` is used if this isn't set. Drafting is off without either |
| `Ai:Model` / `Ai:Effort` | `claude-opus-5-5` / `high` | Model and effort for drafts |
| `Ai:MaxPdfPages` / `Ai:MaxPdfBytes` | 500 / 20 MB | Per-request budget for sending whole PDFs |
| `Ai:MaxTextPagesPerDocument` | 30 | Pages sent as text from documents over the PDF budget |
| `Ai:Enabled` | true | Turn drafting off without removing the key |

Keep secrets in user secrets (`dotnet user-secrets set … --project src/ChipDocs.Api`) or environment
variables, never in `appsettings*.json`.

## Tests

```powershell
dotnet test
```

`LocalFileStoreTests`, `DatasheetMetadataDetectorTests`, `NoteFormatTests` and `ClaudeGeneratorTests` run
without Docker. Everything else starts a `postgres:18` container. Tests never call Claude:
`FakeNoteSectionGenerator` replaces it, and `ClaudeGeneratorTests` check the request body and the parsing
of cited responses offline.

## Database changes

Stop any running API first. Otherwise EF builds against a stale, locked copy and writes an empty migration.

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project src/ChipDocs.Data --startup-project src/ChipDocs.Api --output-dir Migrations
```

## How the main features work

**PDF import.** `POST /api/imports/pdf` stores the file under its hash and extracts each page's text with
PdfPig. `DatasheetMetadataDetector` then guesses the title, document type, doc number, revision,
manufacturer, family and part numbers. It uses the largest text on page 1, the PDF's properties, the first
three pages, a list of known manufacturers and the copyright line. Nothing is saved until the chip is created
with the returned file token.

**Notes.** Templates are Markdown: `# name`, `## Heading {#key}`, then guidance text
(`NoteTemplateMarkdown`). Each chip note section is a row keyed by the section key, so renaming a heading
or switching templates keeps the text. Saves send the row version they started from, and a stale save
returns 409 with the other person's text.

**Links.** `[[target|label]]` is parsed by a Markdig inline parser in the app, so links inside code are
ignored. The server resolves targets (`LinkResolver`): a part number gives a chip; otherwise a document by
doc number, exact title or title prefix, preferring the chip's own documents. Backlinks are a search over
section bodies.

**AI drafts.** `POST /api/chips/{id}/note/sections/{key}/draft` queues a draft. `DraftWorker` writes the
drafts one at a time in the background. `DraftWriter` gathers the chip's documents:
- Whole PDFs go in while they fit the budget.
- Larger documents contribute their best-matching pages, chosen by Postgres full-text search.

`ClaudeNoteSectionGenerator` sends the documents with citations turned on and a cache breakpoint after the
last document. The section instruction comes after the breakpoint, so other sections of the same chip reuse
the cache. Server-side refusal fallbacks are on. `CitationMarkdown` turns page and content-block
citations into `[[DOC#pN|p.N]]` links.

Drafts live in `note_section_drafts`, so the worker never touches a section's row version. Accepting a
draft, or saving an edited one with `FromDraft`, writes the section as `Ai` or `AiEdited` with
`reviewed_at` set. Drafts left queued or running when the API stops are marked failed on the next start.

## Built into the schema

- **Row versions:** every editable table uses Postgres `xmin`. A save based on stale data is refused instead of overwriting.
- **Audit columns:** `created_at/by` and `updated_at/by` are filled by `AuditInterceptor`. The `by` columns stay empty until sign-in is added.
- **Full-text search:** `document_pages.search_vector` is a generated `tsvector` with a GIN index.
- **Part-number search:** a trigram (`pg_trgm`) index on `chips.part_number`.
- **Duplicate files:** `document_revisions.sha256` is unique.
- **One current revision per document** and **one default note template**, both enforced by partial unique indexes.

## Decisions so far

- Used by a team, so the API sits between the app and the database.
- PDFs are on the API server's disk for now (`LocalFileStore`); swap in blob storage behind `IFileStore`.
- AI drafts run on the server, cite their sources, and never enter a note unreviewed.
- Chips aren't linked to boards or products for now.

## Not built yet

- Sign-in and roles. Microsoft Entra ID or ASP.NET Core Identity accounts are the options.
- HTTPS on the API, either through a reverse proxy or by configuring Kestrel.
- Editing and deleting chips, adding documents to an existing chip, and switching a document's current revision.
- Full-text search in the app, and opening a PDF at a specific page.
- Drafting many chips overnight through the Batch API, at half the cost. A shared draft queue across several API servers.
- A history of note section versions, template-defined spec fields, and a richer editor (AvaloniaEdit 12 is available).
