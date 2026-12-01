# ChipDocs

ChipDocs keeps your team's knowledge about the chips you use in one place. Drop in a datasheet and
ChipDocs reads it, files it under the right manufacturer, and gives the chip a note laid out like
every other chip's note. Claude can draft those notes from the datasheet, citing the page for every
fact, and nothing it writes goes into a note until someone on the team has checked it.

I built ChipDocs to see how far I could take a real system by directing Claude Code rather than writing the code myself. I set the requirements, made the design decisions and reviewed every change. Claude wrote the code.
The test suite runs against a real PostgreSQL database, so the generated code's behaviour can be proven rather than trusted. 

![A chip note in ChipDocs: an AI-written section that has been reviewed, an AI draft of the key specs waiting for review with a page link after every value, and a section still being drafted](docs/images/ai-drafts.png)

## What you can do

- **Add a chip by dropping its datasheet.** The part number, manufacturer, family, document type and
  revision are read from the PDF for you to check.
- **Keep notes that look the same for every chip.** The team decides the sections (Overview, Power &
  supply, Gotchas…) once, in a note template.
- **Link things together.** `[[STM32F407VGT6]]` links to another chip and `[[RM0090#p812]]` links to a page
  of a document.
- **Let Claude draft notes from the documents**, with page citations. You accept, edit or discard
  each draft.
- **Work as a team.** Everyone uses the same server, and if two people edit the same section,
  ChipDocs catches it instead of losing someone's work.

## Getting started

### What you need

- Windows 10 or 11. The helper script is PowerShell; on macOS or Linux, see
  [running the pieces by hand](docs/development.md#running-the-pieces-by-hand).
- The [.NET 11 SDK](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/), running
- Git

### 1. Get the code

Clone the repository (or copy the folder), then open PowerShell in it:

```powershell
cd chip_doc_tool
```

### 2. Start ChipDocs

```powershell
.\dev.cmd
```

This starts Docker Desktop if it isn't running, then the database, then the ChipDocs API, then the app.
The first run takes a few minutes while it downloads the database image and builds.

Type `.\dev.cmd`, not `.\dev`: in PowerShell, `.\dev` runs `dev.ps1`, and Windows blocks scripts unless
your PowerShell settings allow them. `dev.cmd` runs the same script without changing any settings.

Leave the window that runs the script open: it's running the API. Press Ctrl+C in it to stop.

### 3. Add your first chip

Drag a datasheet PDF onto the ChipDocs window. Check the details it read from the PDF, fix anything
that's wrong, and click **Add chip**. The chip's note opens, ready to fill in.

### 4. Turn on AI drafts (optional)

ChipDocs works without this. To let Claude draft notes, give the API an Anthropic API key.

1. **Get a key.** Sign in at [console.anthropic.com](https://console.anthropic.com), open **API keys**
   and create one. The account needs billing set up. Keep the key private; anyone who has it can spend
   on your account.

2. **Save it for ChipDocs.** Run these from the ChipDocs folder. The first line asks for the key without
   showing it, so it doesn't end up in your PowerShell history:

   ```powershell
   $key = Read-Host "Anthropic API key" -AsSecureString
   ```

   ```powershell
   dotnet user-secrets set Ai:ApiKey ([Net.NetworkCredential]::new('', $key).Password) --project src/ChipDocs.Api
   ```

   The key is stored in your user profile, outside this folder, so it can't be committed by accident.

3. **Restart ChipDocs.** Press Ctrl+C in the window running `.\dev.cmd`, answer `Y`, then run `.\dev.cmd` again.

4. **Check it worked.** Open a chip that has a datasheet. The **✨ Draft empty sections** button at the
   top of its note should now be clickable. If it's greyed out, hover over it to see why.

Try **✨ Draft** on a single section first to see the quality and cost before drafting whole notes.

## Using ChipDocs

### The window

- **Left:** your chips, grouped by manufacturer, with a filter box. Below them are the note templates.
- **Middle:** tabs of open notes, templates and document pages.
  - Single-click a chip to look at its note in a temporary tab, shown in italics, which your next
    click replaces.
  - Double-click a chip, or start editing, to keep its tab open.
- **Right:** the chip's details and its documents. **Open PDF** opens a document in your PDF viewer.

| Shortcut | Does |
|---|---|
| Ctrl+S | Saves what you're editing |
| Ctrl+W | Closes the tab |
| Ctrl+Enter | Saves the section you're editing |
| Esc | Cancels editing a section |

### Adding chips

- **Drag a datasheet PDF** onto the window, or use **+ Add chip → Import datasheet PDF…**.
  - If the PDF mentions several part numbers, the others show as suggestions you can click.
  - The PDF is attached to the chip, and its text is saved page by page.
- **+ Add chip → Enter details manually…** adds a chip without a document.
- Adding a second chip from the same PDF links the document to both chips rather than storing it twice.
- You can open a PDF with `ChipDocs.Desktop.exe` to go straight to adding it.

### Writing notes

Each note has the sections of its template. Click **Edit** on a section, or click an empty section, to
write in Markdown. Use **Preview** to check how it looks, then **Save**.

| Write | To get |
|---|---|
| `**bold**`, `*italic*`, `` `code` `` | **bold**, *italic*, `code` |
| `- item` | a bullet list |
| `\| a \| b \|` rows | a table |
| `[[STM32F407VGT6]]` | a link to that chip's note |
| `[[RM0090#p812]]` or `[[RM0090#p812\|DMA limits]]` | a link to page 812 of that document, optionally with your own text |

Documents are found by their doc number (such as `RM0090`), or by the start of their title. Clicking a
page link opens that page's text in a tab, with **Open PDF** for the real layout. A link that doesn't
match anything is shown faded.

At the bottom of a note, **Linked from** lists the other notes that link to this chip.

If someone else saves a section while you're editing it, ChipDocs shows you their version. Choose
**Keep mine** or **Use theirs**.

### AI drafts

- **✨ Draft** on a section asks Claude to write that section.
- **✨ Draft empty sections** at the top of a note drafts every section that's still empty.

Drafts are written in the background. A section shows "Claude is drafting this section…" until its
draft is ready.

A finished draft appears under its section. It's labelled **AI draft**, or **Suggested replacement** if
the section already had text. Every fact is followed by a link to the page it came from, such as
**p.5**. Check them, then choose:

- **Accept** to make it the section's text. It's marked "Written by AI, reviewed".
- **Edit** to fix it first. Saving your edit counts as reviewing it.
- **Discard** to throw it away, or **Redraft** to ask again.

**What Claude reads:** the chip's documents, datasheets first. Whole PDFs are sent while they fit,
so it can see tables and figures. For very large documents, such as reference manuals, it gets the pages
that best match the section. The template section's description tells it what to write. It's told to
use only the documents and to say when they don't cover something.

**Cost:** drafts use Claude Opus 5.5, at $4 per million input tokens and $20 per million output tokens.
The first section of a chip pays to read its documents. Other sections of the same chip drafted soon
after reuse that reading at a twentieth of the price. The window running the API shows the tokens each
draft used.

### Note templates

Templates are under **Note templates** on the left. Click one to edit it, or **+** to make a new one.
A template is written in Markdown:

```markdown
# Microcontroller
Notes for MCUs.

## Power & supply {#power}
Supply ranges, power-up sequencing, current-draw surprises.

## Gotchas {#gotchas}
Anything surprising or easy to get wrong.
```

- `#` names the template, and each `##` line is a section.
- The text under a section is shown in empty sections, and it's Claude's instruction when drafting.
- `{#power}` is the section's id. ChipDocs adds one when you save if it's missing. Keep it when you
  rename a section, and existing notes stay attached.

One template is the **default** for new chips. To give a chip a different template, pick one from
**Template** at the top of its note. Text in sections the new template doesn't have is kept and marked
"not in template".

## Running ChipDocs for your team

One person runs the database and API on a machine everyone can reach, and everyone else just runs the app.

> ChipDocs doesn't have sign-in yet. Anyone who can reach the server can read and change everything,
> so only run it on a trusted network.

**On the server**

1. Copy `.env.example` to `.env` and set a strong `POSTGRES_PASSWORD`. To turn on AI drafts, set
   `ANTHROPIC_API_KEY` too. Teammates don't need a key; only the server does.
2. Start it:

   ```powershell
   docker compose --profile server up -d --build
   ```

   The API listens on port 8080. Allow that port through the server's firewall.
3. Back up both Docker volumes, `pgdata` (the database) and `files` (the PDFs), at the same time. Each
   is useless without the other.

**For each teammate**

Build the app once, then share the `publish\desktop` folder. It runs without .NET installed:

```powershell
dotnet publish src/ChipDocs.Desktop -c Release -r win-x64 --self-contained -o publish\desktop
```

Each person points the app at the server once, then opens `ChipDocs.Desktop.exe`:

```powershell
setx CHIPDOCS_API_URL http://your-server:8080
```

## Troubleshooting

| You see | What to do |
|---|---|
| "Can't reach the ChipDocs API" in the status bar | The API isn't running. Run `.\dev.cmd -NoDesktop`, or `.\dev.cmd` to open the app too. On a team setup, check `CHIPDOCS_API_URL` and that the server is up. |
| "…is not digitally signed" or "running scripts is disabled" | Run `.\dev.cmd` rather than `.\dev` or `.\dev.ps1`. |
| "The ChipDocs desktop app is already open" | Close the open ChipDocs window, then run `.\dev.cmd` again. |
| Docker Desktop doesn't start, or shows a WSL error | Restart Docker Desktop. If the error mentions a WSL distribution whose files were deleted, remove it with `wsl --unregister <name>`. |
| The ✨ buttons are greyed out | Hover over them for the reason: either no API key (see [step 4](#4-turn-on-ai-drafts-optional)) or the chip has no datasheet yet. |
| A draft says the API key was rejected | The key is wrong or was revoked. Save it again (step 4) and restart. |
| A draft says Claude is busy (rate limited) | Wait a minute, then click **Try again**. |

## Limitations

- No sign-in or permissions yet.
- You can't edit or delete chips, or add more documents to a chip, after adding it.
- The filter box matches chip names only. Searching inside documents isn't in the app yet.
- Page links open the page's extracted text, not the PDF at that page.
- AI drafts are queued on one API server at a time.

## For developers

How it's built, running the parts by hand, tests and database changes are in
[docs/development.md](docs/development.md).
