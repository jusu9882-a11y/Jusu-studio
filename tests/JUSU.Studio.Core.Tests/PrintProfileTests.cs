using JUSU.Studio.Slicer.Slicing;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class PrintProfileTests
{
    [Fact]
    public void Validate_AcceptsDefaultProfile()
    {
        var profile = new PrintProfile();

        profile.Validate();
    }

    [Fact]
    public void Validate_AcceptsDocumentedBoundaryValues()
    {
        var profile = new PrintProfile
        {
            LayerHeight = 0.05f,
            NozzleDiameter = 0.1f,
            FilamentDiameter = 1f,
            InfillDensity = 0f,
            PrintSpeed = 1f,
            TravelSpeed = 1f,
            BedWidth = 1f,
            BedDepth = 1f,
            NozzleTemperature = 0,
            BedTemperature = 0
        };

        profile.Validate();

        profile = profile with
        {
            LayerHeight = 0.8f,
            NozzleDiameter = 1.2f,
            FilamentDiameter = 3f,
            InfillDensity = 1f,
            PrintSpeed = 300f,
            TravelSpeed = 500f,
            NozzleTemperature = 350,
            BedTemperature = 150
        };

        profile.Validate();
    }

    [Theory]
    [InlineData(-1, 3)]
    [InlineData(21, 3)]
    public void Validate_RejectsBottomSolidLayerCountsOutsideSupportedRange(int bottom, int top)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { BottomSolidLayers = bottom, TopSolidLayers = top }.Validate());
    }

    [Theory]
    [InlineData(3, -1)]
    [InlineData(3, 21)]
    public void Validate_RejectsTopSolidLayerCountsOutsideSupportedRange(int bottom, int top)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { BottomSolidLayers = bottom, TopSolidLayers = top }.Validate());
    }

    [Theory]
    [InlineData(0.049f)]
    [InlineData(0.801f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Validate_RejectsInvalidLayerHeight(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { LayerHeight = value }.Validate());
    }

    [Theory]
    [InlineData(0.099f)]
    [InlineData(1.201f)]
    [InlineData(float.NaN)]
    public void Validate_RejectsInvalidNozzleDiameter(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { NozzleDiameter = value }.Validate());
    }

    [Theory]
    [InlineData(0.999f)]
    [InlineData(3.001f)]
    [InlineData(float.PositiveInfinity)]
    public void Validate_RejectsInvalidFilamentDiameter(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { FilamentDiameter = value }.Validate());
    }

    [Theory]
    [InlineData(-0.001f)]
    [InlineData(1.001f)]
    [InlineData(float.NaN)]
    public void Validate_RejectsInvalidInfillDensity(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { InfillDensity = value }.Validate());
    }

    [Theory]
    [InlineData(0.999f)]
    [InlineData(300.001f)]
    [InlineData(float.PositiveInfinity)]
    public void Validate_RejectsInvalidPrintSpeed(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { PrintSpeed = value }.Validate());
    }

    [Theory]
    [InlineData(0.999f)]
    [InlineData(500.001f)]
    [InlineData(float.NaN)]
    public void Validate_RejectsInvalidTravelSpeed(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { TravelSpeed = value }.Validate());
    }

    [Theory]
    [InlineData(0f, 220f)]
    [InlineData(220f, 0f)]
    [InlineData(float.NaN, 220f)]
    [InlineData(220f, float.PositiveInfinity)]
    public void Validate_RejectsInvalidBedDimensions(float width, float depth)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { BedWidth = width, BedDepth = depth }.Validate());
    }

    [Theory]
    [InlineData(-1, 60)]
    [InlineData(351, 60)]
    [InlineData(200, -1)]
    [InlineData(200, 151)]
    public void Validate_RejectsTemperaturesOutsideSupportedRanges(int nozzle, int bed)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { NozzleTemperature = nozzle, BedTemperature = bed }.Validate());
    }
}
