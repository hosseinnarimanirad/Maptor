# Takes the gallery screenshots: starts the gallery on one sample, sizes the window to 1280x800 at 96 dpi,
# presses the sample's own button (through UI Automation, not the mouse) and saves the window as a PNG.
param(
    [string] $Exe,
    [string] $OutDir,
    [string[]] $Only
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, UIAutomationClient, UIAutomationTypes

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;

public static class Shot
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    public static void Place(IntPtr h, int x, int y, int w, int height) { SetWindowPos(h, IntPtr.Zero, x, y, w, height, 0x0014); }

    public static string Size(IntPtr h) { RECT r; GetWindowRect(h, out r); return (r.R - r.L) + "x" + (r.B - r.T); }

    public static void Save(IntPtr h, string path)
    {
        RECT r; GetWindowRect(h, out r);
        using (var bitmap = new Bitmap(r.R - r.L, r.B - r.T))
        {
            using (var g = Graphics.FromImage(bitmap))
            {
                var hdc = g.GetHdc();
                PrintWindow(h, hdc, 2);   // 2 = PW_RENDERFULLCONTENT: what the compositor has, also for a window that is not on a screen
                g.ReleaseHdc(hdc);
            }
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
'@

# sample folder -> the tooltips of the buttons to press, in order (none: the page as it opens)
$samples = [ordered]@{
    BasicMap          = @()
    GoTo              = @()
    MapLegend         = @('Add a generated layer')
    AttributeTable    = @()
    MapMarkers        = @('Add a few sample markers')
    DrawingLegend     = @()
    Measurement       = @()
    Identify          = @()
    DelaunayVoronoi   = @()
    DayNight          = @('slider:0.5')      # noon UTC: daylight centred on Europe and Africa
    SatellitePosition = @()
    ThemeAndControls  = @()
    Localization      = @()
    OpenFile      = @('Add the sample town written in this format')
    ConvertExport = @('Write the layer in the chosen format', 'Add the written file to the map, beside the original')
    Rasters       = @('A made-up elevation grid over the sample town, shaded')
    EditGeometry  = @()
    Snapping      = @()
}

function Press([IntPtr] $window, [string] $helpText) {
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($window)

    # "slider:0.5" moves the page's first slider to that part of its range (the time of day on the Sun page)
    if ($helpText.StartsWith('slider:')) {
        $part = [double]::Parse($helpText.Substring(7), [Globalization.CultureInfo]::InvariantCulture)
        $isSlider = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Slider)
        $slider = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $isSlider)
        if (-not $slider) { throw 'No slider on the page' }
        $range = $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $range.SetValue($range.Current.Minimum + $part * ($range.Current.Maximum - $range.Current.Minimum))
        return
    }

    $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::HelpTextProperty, $helpText)
    $button = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if (-not $button) { throw "No button with the tooltip '$helpText'" }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

# the gallery runs at 96 dpi whatever the display scale, so every picture is the same size
$env:__COMPAT_LAYER = 'DpiUnaware'

foreach ($name in $samples.Keys) {
    if ($Only -and $Only -notcontains $name) { continue }

    $process = Start-Process -FilePath $Exe -ArgumentList '--sample', $name -PassThru
    try {
        $deadline = (Get-Date).AddSeconds(40)
        while ($process.MainWindowHandle -eq [IntPtr]::Zero) {
            if ((Get-Date) -gt $deadline) { throw "The gallery window did not open for $name" }
            Start-Sleep -Milliseconds 300
            $process.Refresh()
        }
        $window = $process.MainWindowHandle

        [Shot]::Place($window, -4000, 100, 1280, 800)
        Start-Sleep -Seconds 9          # the page, its made-up data and the base map tiles

        foreach ($tooltip in $samples[$name]) {
            Press $window $tooltip
            Start-Sleep -Seconds 6
        }

        $path = Join-Path $OutDir "$name.png"
        [Shot]::Save($window, $path)
        "{0,-14} {1}  {2:N0} bytes" -f $name, [Shot]::Size($window), (Get-Item $path).Length
    }
    finally {
        if (-not $process.HasExited) { $process.Kill() }
    }
}
