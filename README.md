# MarkdownSeek

*English · [한국어](README.ko.md)*

A Notepad++ plugin that previews Markdown inside the editor and finds the documents in a work folder by their words
and by their meaning. Meaning search uses a local embedding model (Ollama and the like). It started from
[MarkdownViewer++](https://github.com/nea/MarkdownViewerPlusPlus) and the rendering was rewritten on WebView2.

![MarkdownSeek previewing a document in Notepad++](data:image/jpeg;base64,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)

*The screenshot shows the Korean UI. The plugin also runs in English — see [Language](#language).*

## Features

**Preview**

- Renders the current document live in a docking panel. While you type, only the body changes and your reading
  position stays.
- Code blocks: a language label, highlighting (highlight.js), and one click to copy the original text.
- Scroll the editor and the preview follows the same line; scroll the preview and the editor follows. Scrolling the
  preview never moves the caret.
- Shows images with a path relative to the document (`./a.png`, `../img/b.png`).
- Light and dark themes. It can follow Notepad++'s dark mode. You can add your own CSS.
- Exports to an HTML file, a PDF file, or the clipboard with formatting.
- An extension filter chooses which files are previewed.
- **Markdown syntax examples**: open them from the menu, the toolbar or the General tab of the settings dialog. A
  document showing headings, lists, tables, code, footnotes and more opens in the editor, with the preview. It is a
  copy in `samples\` in the config folder, so try editing it (delete it and a fresh copy is made next time).
- Preview (`M↓`), Search (magnifier) and Syntax examples (document) buttons are added to the Notepad++ toolbar. Turn them off on the General tab
  of the settings dialog (takes effect after you restart Notepad++).
- With the default settings nothing goes out to the network. `http(s)` images in a document are fetched only when
  "Show remote images" is on in the settings. Images on a network share (`\\host\share`) named by a document are
  never opened.
- Scripts inside a document are not executed.

**Work folder search**

- The search panel docks separately from the preview (**Plugins > MarkdownSeek > Open/Close Search**). It
  starts at the bottom; drag it elsewhere and Notepad++ remembers that place.
- You use one work folder. Set it with **Set Work Folder...** or **Use Current Document's Folder as Work Folder** in
  the menu, or the button in the search panel. It changes often, so it is not in the settings dialog. The folder
  opens in Notepad++'s "Folder as Workspace" pane, and the search panel shows its name and document count.
- Which files are searched is set by "Extensions to search" on the Search tab of the settings dialog (md, markdown,
  txt, sql by default). A whole drive, your whole user folder and network paths cannot be work folders. Dot folders
  such as `.git`, hidden items and links (symbolic links, junctions) are skipped.
- **Word search** runs as soon as you stop typing. It finds documents that contain every word you typed; `"quotes"`
  keep a phrase together; case is ignored. Korean is matched as a substring. Documents whose file name matches come
  first, and the matching lines are shown with the words highlighted. It never uses the network.
- **Meaning search** (off by default): turn it on in the Search tab and the documents in the work folder are split
  into chunks and indexed by an embedding server, so documents with a similar meaning are found even when the words
  differ. Word results appear first; when the meaning search finishes, the list is replaced by the merged results.
  Each result is marked `words`, `meaning` or `words · meaning`.
- When the meaning search finishes, each result shows its **similarity** to the query (higher is closer) and the list
  is sorted by it. Word-only results get a similarity too if they are indexed; documents not indexed yet come last
  without one.
- Meaning results show only documents whose similarity is close to the best one. The **Narrow / Normal / Wide** list
  next to the search box searches again right away. Narrow it when unrelated documents show up, widen it when the one
  you want is missing. The exact numbers (similarity gap, max documents) can be set under "Meaning results" on the
  Search tab of the settings. The index is not rebuilt.
- Click a result, or pick it with ↓/↑ and press Enter, to open that file at that line. Esc clears the query.

**Index**

- Indexing runs in the background, one file at a time. A line at the top of the search panel shows the progress
  (done / total, a progress bar, time left). [Details] shows the model, the indexed documents and chunks, files that
  failed and why, and files still waiting, with [Pause] [Stop] [Compare again] [Rebuild].
- After the first run only changed files are indexed again. Vectors are keyed by the content of each chunk, so
  renaming, moving or copying a file never embeds it again, and editing one part of a document embeds only that part.
- The work folder is watched: files you create, change or delete are picked up within seconds. Changes made while
  Notepad++ was closed are found by comparing the folder the next time it starts.
- Changing the work folder while indexing asks what to do: [Keep indexing the previous folder] [Stop indexing]
  [Don't change the folder]. A stopped index continues when you come back to that folder.
- Changing the model in the settings does not rebuild the index by itself. The status line offers [Rebuild]; until
  then only word search is used.
- When the embedding server is not reachable, it tries once more, then stops and shows why, with [Retry]. Word
  search keeps working.

**Setting up an embedding server** (only for meaning search)

```powershell
# Install Ollama (https://ollama.com), then pull an embedding model. bge-m3 handles Korean and English well (about 1.2GB).
ollama pull bge-m3
```

Turn on "Use meaning search" on the Search tab and a "Setting up Ollama" guide appears (a download link, the
`ollama pull` command for the model in the model box with [Copy], and a link to other embedding models). The endpoint is `http://localhost:11434/v1` and the model `bge-m3`
(both are the defaults). [Check connection] lists the server's embedding models and shows the model's dimensions.
Any server with an OpenAI-compatible `/v1/embeddings`, such as LM Studio, works too.

- On a CPU-only PC bge-m3 takes 2-3 seconds per chunk (about 1,000 characters), so the first index of 1,000
  documents takes hours. Search works meanwhile, and meaning results cover what has been indexed so far.
- On a PC short of memory you can use Ollama on another PC (`http://192.168.0.10:11434/v1` and so on). For an
  address outside this PC a dialog asks once to confirm that every document in the work folder will be sent there;
  refuse and meaning search stays off.
- With a server on this PC (localhost) no document leaves the PC.

**Keys and security**

- A key for a server that needs one is encrypted with Windows DPAPI (current user) and stored in `settings.json`. It
  cannot be unlocked on another PC or under another Windows account. The settings dialog never shows a stored key
  again, and keys never appear in the log or in error messages.
- Embedding calls are made by the plugin (C#) itself. The web page in the search panel never goes out to the network.
- The log records states and counts only: never queries, document content or the paths of results.
- The index (chunk keys, line ranges, headings, vectors) is stored per work folder under `index\` in the config
  folder. It holds no document text, but headings and vectors reveal something of the content. Delete it and the
  next start indexes from scratch.

The folder does not always open in the pane automatically. That happens when "Open all files of folder instead of
launching Folder as Workspace on folder dropping" is on in Notepad++'s preferences. The search panel then says so,
and you can add it yourself from **View > Folder as Workspace**. Changing the work folder leaves the earlier folder in
the pane; remove it there if you do not want it.

The printing and "send by Outlook mail" of the original are not here. The original's settings (INI) are not
imported.

### Coming from an earlier version

This plugin used to be called **AIMarkdownPlusPlus**. `install.ps1` removes a plugin folder installed under that name
(with both present, both would load). The first start copies `settings.json`, `index\` and `samples\` from the old
config folder (`...\config\AIMarkdownPlusPlus\`) to the new one (`...\config\MarkdownSeek\`). The old folder is
left in place; delete it once you see everything moved. Docked panels start in their default places again.

AI chat has been removed. The chat settings (provider, model, Claude key) are no longer read, and "Extensions the AI
may read" moves to "Extensions to search". The `chats\` (conversations, unencrypted JSON) and `backups\` (originals
from before a proposal) folders left by the earlier version are not touched. The plugin no longer uses them; delete
them from the config folder if you do not need them.

## Language

The UI is Korean or English. Choose it on the General tab of the settings dialog:

| Setting | What it does |
|---------|--------------|
| Automatic (default) | Follows the Notepad++ language (Settings > Preferences > General > Localization): Korean when Notepad++ is in Korean, English otherwise |
| 한국어 | Always Korean |
| English | Always English |

It takes effect after you restart Notepad++, because menu names are registered when the plugin starts.

## Requirements

| Item | Needs |
|------|-------|
| Notepad++ | x64. Verified on 8.5.7. Following dark mode needs 8.4.1 or newer |
| Windows | 10 or 11 |
| .NET Framework | 4.8 |
| WebView2 runtime | Required. It ships with Windows 11 and recent Windows 10; without it the panel shows how to get it |
| Embedding server | Only for meaning search. Ollama (or any server with an OpenAI-compatible `/v1/embeddings`) and an embedding model (for example `bge-m3`) |

It can be installed alongside the original MarkdownViewer++: the name, the menu and the config folder all differ.

## Build

The .NET SDK 9 or newer is all you need. Visual Studio is not required.

```powershell
dotnet build MarkdownSeek.sln -c Release
dotnet test MarkdownSeek.sln -c Release --no-build
```

The build leaves a deployment folder in `dist\MarkdownSeek\`.
Name the solution file: pointing at the folder alone may fail to find what to build.

## Install

Close Notepad++ first. The script builds the solution (Release) and then installs it, so there is no separate
build step. Installing under `C:\Program Files` needs an administrator PowerShell.

```powershell
.\scripts\install.ps1                               # build, then install to C:\Program Files\Notepad++
.\scripts\install.ps1 -NppDir D:\tools\npp          # another location, or a portable copy
.\scripts\install.ps1 -NoBuild                      # install the existing dist folder without building
.\scripts\install.ps1 -Uninstall                    # remove it (settings and logs stay)
```

By hand: copy the whole `dist\MarkdownSeek` folder into Notepad++'s `plugins` folder.

Once installed, open it with **Plugins > MarkdownSeek > Open/Close Preview** (or **Open/Close Search**). There
is no default shortcut; assign one in Notepad++'s shortcut mapper if you want it.

## Settings and logs

| File | Where |
|------|-------|
| Settings | `%APPDATA%\Notepad++\plugins\config\MarkdownSeek\settings.json` |
| Log | `plugin.log` in the same folder (rolled once to `plugin.log.1` past 1MB) |
| WebView2 profile | `WebView2\` in the same folder |
| Copy of the syntax examples | `samples\` in the same folder |
| Meaning search index | `index\<one per folder>\` in the same folder (`manifest.json`, `vectors.bin`) |
| Conversations and originals from an earlier version | `chats\`, `backups\` in the same folder (no longer used; safe to delete) |

With a portable Notepad++ it is `<Notepad++ folder>\plugins\Config\MarkdownSeek\`.
Change the settings from **Settings...** in the menu. Only the developer tools (`DevToolsEnabled`) are turned on by
editing `settings.json` directly.

## Verifying

### Automatic

```powershell
dotnet test MarkdownSeek.sln -c Release --no-build
.\scripts\smoke-test.ps1 -NppDir <portable Notepad++ folder>
.\scripts\smoke-test.ps1 -NppDir <portable Notepad++ folder> -Semantic
```

The smoke test puts the plugin in a portable Notepad++, starts it, checks the following and closes itself:
the plugin loads, WebView2 lives in the panel, rendering and highlighting, document images, scroll sync, HTML and
PDF export, and the search panel. An installed Notepad++ is left alone (a folder without `doLocalConf.xml` is
refused). A copy of an installed Notepad++ folder with an empty `doLocalConf.xml` (and an empty `plugins` folder)
works as a portable one.

`-Semantic` also checks meaning search. It starts a fake embedding server (`scripts\fake-embedding-server.py`, needs
Python, listens on 127.0.0.1 only), indexes a work folder copied from `tests\samples`, types a query into the search
panel and requires meaning results among the merged results. The log gets `Smoke index: files=…` and
`Smoke meaning search: results=…, semantic=…`. No real model is used.

To give your own settings, use `-SettingsJson` with `-Expect`:

```powershell
# With a work folder: the search panel shows the document count (\ is JSON here, so write \\)
.\scripts\smoke-test.ps1 -NppDir <folder> `
    -SettingsJson '{"WorkFolder":"<repository path>\\tests\\samples"}' `
    -Expect 'Search rendered: state=ok, scanning=False, documents=[1-9]'

# When the work folder is gone
.\scripts\smoke-test.ps1 -NppDir <folder> -SettingsJson '{"WorkFolder":"C:\\no-such-folder\\x"}' -Expect 'Search rendered: state=missing'
```

To watch it yourself, set `MDSEEK_SMOKE=1` and `MDSEEK_SMOKE_HOLD=1` and start the portable Notepad++ with
`-multiInst`: it stays open after the checks. Adding `MDSEEK_SMOKE_COMMAND=search.useCurrentFolder` also runs that
command. Always start a portable Notepad++ with `-multiInst`; without it, the command goes to the Notepad++ window
already in use.

### By hand

Some things cannot be checked automatically: the panels while you type, export dialogs, IME input in the search
box, focus between the panel and the editor, meaning search with a real Ollama (indexing time, quality, pausing,
renames, the folder-change question), and the environment (installed next to the original, `C:\Program Files`, no
network, large files). The list of those items, with what has and has not been verified, is kept in the Korean
README: [직접 눌러 봐야 하는 것](README.ko.md#직접-눌러-봐야-하는-것). It uses the documents in `tests\samples\`.

## Layout

```
src/MarkdownSeek.NppPlugin/   the plugin (.NET Framework 4.8, x64)
  PluginEntry.cs, PluginRoot.cs     the Notepad++ entry points and where everything is put together
  Infrastructure/                   Notepad++ interop, the WebView2 host, panels, the message router, settings,
                                    Markdown conversion
  Viewer/                           the preview panel: rendering, scroll sync, export
  Search/                           the search panel: the work folder (WorkspaceController), searching and merging
                                    results (SearchController), the index and its status (IndexController),
                                    checking the embedding connection (EmbeddingProbe)
  assets/                           the web pages in the panels (index.html, search.html, CSS, JS, highlight.js)
src/MarkdownSeek.Core/        Workspace/: work folder path checks, counting and listing files
                                    Search/: queries, the text cache, word search, merging results (RRF)
                                    Indexing/: chunking, content keys, the vector store, change detection,
                                    the index worker, the folder watcher, the embedding client
                                    Providers/: HTTP sending (HttpSender) and error classification
tests/                              unit tests and sample documents
build/                              putting the deployment folder together, the native export step
scripts/                            install.ps1, smoke-test.ps1, fake-embedding-server.py (the fake embedding server for smoke tests)
docs/                               plan and design documents
```

`Viewer` and `Search` do not reference each other and never touch the Notepad++ interop code directly. Each declares
its own panel and menu commands. "Is this path inside the work folder" is decided in one place, `WorkspacePath` in
`Core`. The network is reached only through `HttpSender` in `Core/Providers`, and key encryption happens only in
`SecretProtector`. Each web message type has one handler. The tests (`ArchitectureTests`) check these rules. The
design documents have the details (in Korean):
[the viewer](docs/02-design/features/ai-markdown-plusplus.design.md),
[work folder search and the index](docs/02-design/features/workspace-search.design.md).

## License

MIT. See [LICENSE](LICENSE).

It started from MarkdownViewer++ (Savas Ziplies, MIT). The licenses of the libraries shipped with it are in
[licenses/](licenses/README.md).
