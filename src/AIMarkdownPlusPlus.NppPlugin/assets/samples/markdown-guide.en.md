# Markdown syntax examples

> Edit the text in the editor on the left and the preview on the right changes as you type.
> Feel free to change this file. Delete it and a fresh copy is made the next time you open the examples.

## 1. Headings

```markdown
# Heading 1
## Heading 2
### Heading 3
#### Heading 4
```

### Heading 3
#### Heading 4

## 2. Paragraphs and line breaks

A blank line starts a new paragraph.
A plain line break keeps going in the same paragraph.

End a line with two spaces  
and the line breaks right there. A `\` at the end of the line works too.\
Like this.

## 3. Text styles

| You write | You get |
|---|---|
| `**bold**` | **bold** |
| `*italic*` | *italic* |
| `***bold italic***` | ***bold italic*** |
| `~~strikethrough~~` | ~~strikethrough~~ |
| `` `code` `` | `code` |
| `H~2~O` | H~2~O |
| `2^10^` | 2^10^ |
| `++inserted++` | ++inserted++ |
| `==highlight==` | ==highlight== |

To write a special character as it is, put `\` before it: \*asterisks\*, \# hash, \[brackets\]

## 4. Lists

A bulleted list starts with `-`, `*` or `+`.

- Apple
- Pear
  - Indent for a nested list
  - Two or four spaces
- Grape

A numbered list starts with a number and a dot. Numbering continues from the first number on its own.

1. First
1. Second
1. Third

Task list:

- [x] Done
- [ ] To do
- [ ] Also to do

## 5. Links

- A link: [Notepad++](https://notepad-plus-plus.org)
- A bare address: <https://commonmark.org/help/>, https://github.com
- A heading in this document: [go to Tables](#7-tables)
- A reference link: [the Markdown Guide][guide]

[guide]: https://www.markdownguide.org "Markdown Guide"

Clicking a link in the preview opens it in your default browser.

## 6. Images

```markdown
![Alt text](markdown-guide.svg "A title shown on hover")
```

![The Markdown mark](markdown-guide.svg "The Markdown mark")

Use a path relative to the document (`./img/a.png`, `../b.png`).
Images from the internet (`https://...`) appear only when "Show remote images" is on in the settings.

## 7. Tables

| Left aligned | Centered | Right aligned |
|:---|:---:|---:|
| Apple | 3 | $1.20 |
| Pear | 10 | $25.00 |
| **Total** | | **$26.20** |

The position of `:` sets the alignment. Write a `|` inside a cell as `\|`.

## 8. Quotes

> A quote starts with `>`.
>
> > Quotes can be nested.
>
> - Lists and **styles** work inside a quote too.

## 9. Code

Inside a sentence, wrap it in `` `backticks` ``: `git status`

For several lines, wrap them in three backticks and name the language to get colors. Hover over a code block for a [Copy] button.

```csharp
public static int Add(int a, int b)
{
    return a + b; // add
}
```

```python
def greet(name: str) -> str:
    return f"Hello, {name}"
```

```json
{ "name": "AIMarkdownPlusPlus", "version": "0.1.0", "tags": ["markdown", "notepad++"] }
```

```sql
SELECT name, COUNT(*) AS n FROM docs GROUP BY name ORDER BY n DESC;
```

    Lines indented by four spaces are a code block too (without colors).

## 10. Horizontal rule

Three or more `---`, `***` or `___`:

---

## 11. Footnotes

You can add footnotes.[^1] They can have names too.[^note]

[^1]: They are collected at the bottom of the document.
[^note]: A footnote can hold **styles** and [links](https://commonmark.org).

## 12. Definition lists

Markdown
:   A light syntax that writes formatting with plain characters

Preview
:   Showing Markdown turned into HTML

## 13. Abbreviations

*[HTML]: HyperText Markup Language

Hover over HTML to see what it stands for.

## 14. Other things

- Emoji are written as they are: 😀 ✅ 📌
- A `<script>` in a document is never run.

---

More syntax: [CommonMark help](https://commonmark.org/help/) · [Markdown Guide](https://www.markdownguide.org/basic-syntax/)
