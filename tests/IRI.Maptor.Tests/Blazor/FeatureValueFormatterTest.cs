using IRI.Maptor.Presentation.Blazor.FeatureTable;

namespace IRI.Maptor.Tests.Blazor;

public class FeatureValueFormatterTest
{
    [Fact]
    public void Null_IsADash()
    {
        Assert.Equal("—", FeatureValueFormatter.Format(null));
    }

    [Fact]
    public void Numbers_GetPersianDigits_AndKeepTheirDecimalPoint()
    {
        Assert.Equal("۱۲.۵", FeatureValueFormatter.Format(12.5));
        Assert.Equal("۴۰۰", FeatureValueFormatter.Format(400));
    }

    [Fact]
    public void Text_KeepsItsLettersAndGetsPersianDigits()
    {
        Assert.Equal("Line ۲۳۰ kV", FeatureValueFormatter.Format("Line 230 kV"));
    }

    [Fact]
    public void Dates_AreShownInThePersianCalendar()
    {
        // 20 March 2024 is 1 Farvardin 1403.
        var date = new DateTime(2024, 3, 20, 0, 0, 0, DateTimeKind.Unspecified);

        Assert.Equal("۱۴۰۳/۰۱/۰۱", FeatureValueFormatter.Format(date));
    }
}
