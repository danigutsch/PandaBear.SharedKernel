# PandaBear.SharedKernel.Markdown

Reads the headings of a Markdown document and the lines outside fenced code.

## Install

```sh
dotnet add package PandaBear.SharedKernel.Markdown --prerelease
```

## Use

```csharp
string[] lines = ["# Setup", "```", "# not a heading", "```", "## Setup"];

foreach (var (level, title, anchor) in MarkdownHeadings.Read(lines))
{
    Console.WriteLine($"{level} {title} #{anchor}");
}
// 1 Setup #setup
// 2 Setup #setup-1
```

- `Read` gives each heading the anchor that GitHub gives it, with a number for a repeated one. It reads headings that start with
  `#`, not underlined ones.
- `NonFencedLines` returns the lines outside fenced code, each with its number.
