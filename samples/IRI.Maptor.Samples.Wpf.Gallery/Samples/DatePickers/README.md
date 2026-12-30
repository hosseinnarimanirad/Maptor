# Date picker and calendar

A date box and a calendar that work in the calendar of the UI language: Jalali and right to left in Persian, Gregorian in every other language. `SelectedDate` is a plain `DateTime?` in all of them, so view models, services and databases never see which calendar the user works in.

![Date picker and calendar](screenshot.png)

## What it shows

- `MaptorDatePicker` in its Normal and Small sizes: typed or chosen from the pop-up, with Latin or Persian digits.
- `EarliestDate` / `LatestDate`, and `AllowsNoDate="False"` for a date that is required.
- `MaptorCalendar` on its own, sharing the picker's date.
- Both following a change of language at once: month names, first day of the week, digits and direction.

## The essential code

```xml
<maptor:MaptorDatePicker SelectedDate="{Binding StartDate}" />

<maptor:MaptorDatePicker SelectedDate="{Binding StartDate}"
                         EarliestDate="{Binding FirstDay}" AllowsNoDate="False"
                         Style="{StaticResource IRI.Maptor.Styles.MaptorDatePicker.Small}" />

<maptor:MaptorCalendar SelectedDate="{Binding StartDate}" />
```

## Keys

| Where | Key | Does |
|---|---|---|
| Box | Enter / Esc | take the typed date / bring back the date there was |
| Box | F4, Alt+Down | open the calendar |
| Calendar | arrows | a day or a week |
| Calendar | PageUp, PageDown | a month; with Ctrl, a year |
| Calendar | Home, End | the ends of the month |
| Calendar | Enter, Space | choose |
| Calendar | Esc | from the months or years back to the days, then close |

## How to run

```bash
dotnet run --project samples/IRI.Maptor.Samples.Wpf.Gallery -- --sample DatePickers
```

Source: [`DatePickerSample.xaml`](DatePickerSample.xaml), [`DatePickerSample.xaml.cs`](DatePickerSample.xaml.cs).

---
[Back to the gallery](../../README.md) · [Samples index](../../../README.md)
