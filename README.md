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

## The desktop app

It's laid out like VS Code:

- **Left:** the chips, grouped by manufacturer with a filter box, and the note templates below them.
  Single-click a chip to open its note in a preview tab (italic title, replaced by the next single-click).
  Double-click, or start editing, to keep the tab.
- **Middle:** tabs of open chip notes, note templates and document pages. Ctrl+S saves and Ctrl+W closes a tab.
- **Right:** the active chip's details and documents, with Open PDF.

## Chip notes

Every chip's note has the sections of a **note template**, in the template's order, so notes look the
same across chips. Each section is Markdown, saved on its own. Click **Edit** (or an empty section), write,
switch to **Preview** to check it, and save with **Save**, Ctrl+Enter or Ctrl+S. Esc cancels.

- **Links:** `[[STM32F407VGT6]]` opens that chip's note. `[[RM0090#p812]]` or `[[RM0090#p812|label]]` opens
  page 812 of that document as a tab showing its text, with Open PDF. Documents are matched by doc number,
  then by title (a prefix is enough). Links that match nothing are shown faded. **Linked from** at the end of
  a note lists the other notes that link to the chip.
- **Edits that clash:** if someone else saved the section while you were editing, you're shown their
  version and choose **Keep mine** or **Use theirs**. Nothing is silently overwritten.
- **Templates** are Markdown too. Edit one from **Note templates** on the left, or add one with **+**:

  ```markdown
  # Microcontroller
  Optional description.

  ## Power & supply {#power}
  Guidance: what belongs here. It's shown in empty sections, and will be the AI's instruction.
  ```

  `# ` names the template, each `## ` is a section, and `{#key}` is the section's stable id. Keys are
  generated when missing and always written out on save, so renaming a heading later keeps the text.
  If a chip switches to a template without one of its sections, that text is kept and shown with a
  "not in template" badge. One template is the default, and chips without their own template use it.
  A starter **Default** template is created automatically.

## AI drafts

Claude can draft note sections from a chip's documents, with page citations. Nothing it writes goes into a
note until a person reviews it.

- **✨ Draft** on a section, or **✨ Draft empty sections** at the top of a note, queues drafts. They're
  written in the background on the API server, so the API key never leaves the server.
- Each draft appears under its section as **AI draft**, or as **Suggested replacement** when the section
  already has text. Its citations are page links such as `[[DS8626#p12|p.12]]` that open the cited page.
  - **Accept** makes it the section's text, marked "Written by AI, reviewed".
  - **Edit** opens it in the editor; saving it counts as the review.
  - **Discard** and **Redraft** do what they say.
- If someone changed the section while you were reviewing, Accept is refused and you're asked to look again.
- Claude is told to work only from the attached documents and to say when they don't cover something.
  The template section's guidance is its instruction.

**What Claude is given:** the chip's documents, datasheets first. Each document goes in as the whole PDF,
so tables and figures are visible, until `Ai:MaxPdfPages` / `Ai:MaxPdfBytes` per request are used up.
Larger documents, such as reference manuals, contribute their `Ai:MaxTextPagesPerDocument` pages that
best match the section, as extracted text.

**Turning it on:** the API needs an Anthropic API key. Without one, drafting shows as unavailable.

```powershell
dotnet user-secrets set Ai:ApiKey <your-key> --project src/ChipDocs.Api   # development
```

On a server, set `ANTHROPIC_API_KEY` (docker-compose passes it through from `.env`).

**Model and cost:** `Ai:Model` defaults to `claude-opus-5-5` at `Ai:Effort` high. Opus 5.5 costs $4 per
million input tokens and $20 per million output tokens. The documents are sent first and cached, so the
other sections of the same chip drafted within a few minutes read them at the cache price ($0.20 per
million). Each draft's token counts are logged by the API and stored with the draft. Refusal fallbacks
are on: if a safety check declines a request, the server re-serves it on a fallback model.

## Adding chips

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

`LocalFileStoreTests`, `DatasheetMetadataDetectorTests`, `NoteFormatTests` and `ClaudeGeneratorTests` run
without Docker. Everything else starts a `postgres:18` container. Tests never call Claude: a stand-in
generator (`FakeNoteSectionGenerator`) replaces it.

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
- AI drafts run on the server with Claude (`INoteSectionGenerator`), cite their sources, and never enter a note unreviewed.
- PDFs on the API server's local disk for now → `LocalFileStore`, which can be swapped for blob storage.
- No linking of chips to boards/products for now.

## Not built yet

- Sign-in and roles. Still to decide: Microsoft Entra ID, or ASP.NET Core Identity accounts.
- HTTPS on the API (terminate TLS at a reverse proxy or configure Kestrel).
- Drafting several chips overnight through the Batch API, which costs half as much. Drafts are queued
  in memory on one API server, so a second server would run its own queue.
- Opening a PDF at a specific page. Page links show the page's extracted text; Open PDF opens the whole file.
- An insert-link helper in the editor, and a nicer editor (line numbers, Markdown highlighting).
- History of past versions of note sections.
- Template-defined spec fields (supply voltage, flash, …) for comparing chips.
- Editing or deleting chips, adding more documents to an existing chip, and switching a document's current revision.
- Full-text search in the app. Page text is stored and indexed, but the filter box only matches chip names so far.
- Errata endpoints.
