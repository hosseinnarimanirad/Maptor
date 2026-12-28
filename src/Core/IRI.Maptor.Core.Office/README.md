# IRI.Maptor.Core.Office

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Core.Office?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Core.Office/)
[![Target](https://img.shields.io/badge/netstandard2.1-512BD4)](https://learn.microsoft.com/dotnet/standard/net-standard)

Office documents made from templates, built on DocumentFormat.OpenXml; Office itself is not needed. Today it covers Word: a form designed in Word is filled with values and pictures, and keeps its own look.

## Installation

```bash
dotnet add package IRI.Maptor.Core.Office
```

## Features

- `WordEdit.SetValue`: fills a table cell. Highlighted example text in the form is replaced and gives the value its formatting; a cell with only a label gets the value after it
- `WordEdit.RemoveLeftoverExamples`: takes out every example that got no value
- `WordEdit.ReplacePicture` / `ReplacePictureInItsBox`: puts a PNG or JPEG in place of the form's picture, at a given size or as large as fits, its proportions kept
- `WordFields`: fills a form by names instead. A value goes in every content control with that tag, in the body, headers and footers; a table row can be repeated for a list, a paragraph or table taken out, and a picture found by its name
- Row heights, column widths and grid columns (`SetHeight`, `SetWidth`, `SetGrid`), and runs that copy the form's formatting (`PlainProperties`, `WithSize`, `NewRun`)

## Usage

```csharp
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

using IRI.Maptor.Core.Office.Word;

File.Copy("form.docx", "filled.docx");

using var document = WordprocessingDocument.Open("filled.docx", true);

var main = document.MainDocumentPart!;
var table = main.Document.Body!.Elements<Table>().First();
var cells = WordEdit.Cells(WordEdit.Rows(table)[0]);

WordEdit.SetValue(cells[1], "Anna");
WordEdit.ReplacePictureInItsBox(main, WordEdit.Pictures(table)[0], File.ReadAllBytes("logo.png"));
WordEdit.RemoveLeftoverExamples(main.Document.Body);

main.Document.Save();
```

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Core.Office/) · [Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) · [Back to IRI.Maptor.Core](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/README.md)
