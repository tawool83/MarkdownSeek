# MarkdownSeek

*English · [한국어](README.ko.md)*

A Notepad++ plugin that previews Markdown inside the editor and finds the documents in a work folder by their words
and by their meaning. Meaning search uses a local embedding model (Ollama and the like). It started from
[MarkdownViewer++](https://github.com/nea/MarkdownViewerPlusPlus) and the rendering was rewritten on WebView2.

![Preview: the Markdown syntax examples in the editor and the rendered page beside it](docs/images/preview.png)

![Search: a work folder searched for "database outage"; results found by words and by meaning, each with its similarity](docs/images/search.png)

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
