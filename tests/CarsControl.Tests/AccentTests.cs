using CarsControl.Core.Settings;
using Xunit;

namespace CarsControl.Tests;

public sealed class AccentTests
{
    [Fact]
    public void Blue_preset_is_the_scheme_blue_and_other_choices_keep_their_names()
    {
        Assert.Equal("#3D8BFF", Defaults.CarsBlue);
        var json = System.Text.Json.JsonSerializer.Serialize(new AppearanceSettings { Accent = AccentChoice.Blue },
            new System.Text.Json.JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });
        Assert.Contains("\"Blue\"", json);
        Assert.Equal(AccentChoice.Cars, new AppearanceSettings().Accent);
    }
}
