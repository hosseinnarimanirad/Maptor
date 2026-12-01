# Gallery screenshots

`Take-GalleryScreenshots.ps1` takes the `screenshot.png` of every page of the
[WPF gallery](../../samples/IRI.Maptor.Samples.Wpf.Gallery/README.md): the picture at the top of each sample's
README, which the website also shows on its sample cards.

For each sample it starts the gallery on that page (`--sample <folder>`), sizes the window to 1280 × 800 at
96 dpi, presses the page's own button where the page starts empty (for example **Add** on "Open a file"), and
saves the window as a PNG. The window is placed off the screen and the buttons are pressed through UI
Automation, so the mouse and the keyboard stay free while it runs (about 20 seconds per sample).

## How to run

Publish the gallery, then point the script at the executable and at a folder for the pictures:

```powershell
dotnet publish samples/IRI.Maptor.Samples.Wpf.Gallery -c Release -r win-x64 --self-contained true -o artifacts/gallery

powershell -ExecutionPolicy Bypass -File tools/GalleryScreenshots/Take-GalleryScreenshots.ps1 `
    -Exe artifacts/gallery/IRI.Maptor.Samples.Wpf.Gallery.exe -OutDir artifacts/shots
```

`-Only Snapping` takes one sample. Look at the pictures, then copy each `<Folder>.png` to
`samples/IRI.Maptor.Samples.Wpf.Gallery/Samples/<Folder>/screenshot.png`.

## Notes

- A new sample needs a line in the `$samples` table at the top of the script: its folder name and the
  tooltips of the buttons to press, in order (none when the page already shows something as it opens).
- The base map tiles come from the network; a picture taken before they arrive shows a grey map. Raise the
  waiting time in the script on a slow connection.
- Run it from Windows PowerShell or PowerShell 7 on Windows. It is not part of `IRI.Maptor.sln`.

---

Back to the [repository README](../../README.md).
