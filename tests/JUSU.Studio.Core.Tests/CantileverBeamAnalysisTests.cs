using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class CantileverBeamAnalysisTests
{
    [Fact]
    public void Analyze_CantileverMatchesEulerBernoulliReferenceCase()
    {
        // 1 m steel-like beam, 20 × 10 mm section, 100 N tip load.
        var input = new CantileverBeamInput(
            LengthMeters: 1,
            WidthMeters: 0.02,
            HeightMeters: 0.01,
            YoungsModulusPascals: 200e9,
            TipLoadNewtons: 100,
            YieldStrengthPascals: 250e6,
            SafetyFactorTarget: 1.5);

        var result = CantileverBeamAnalysis.Analyze(input);

        Assert.Equal(1.6666666667e-9, result.SecondMomentOfAreaM4, 18);
        Assert.Equal(100, result.MaximumBendingMomentNewtonMeters, 8);
        Assert.Equal(30e6, result.MaximumBendingStressPascals, 3);
        Assert.Equal(0.01, result.TipDeflectionMeters, 8);
        Assert.Equal(100, result.FixedSupportReactionNewtons, 8);
        Assert.Equal(250d / 30d, result.FactorOfSafety, 8);
        Assert.True(result.MeetsTargetSafetyFactor);
        Assert.True(result.SmallDeflectionAssumptionSatisfied);
    }

    [Fact]
    public void Analyze_ZeroLoadReturnsZeroStressAndDeflection()
    {
        var result = CantileverBeamAnalysis.Analyze(new CantileverBeamInput(
            1, .02, .01, 200e9, 0, 250e6));

        Assert.Equal(0, result.MaximumBendingStressPascals);
        Assert.Equal(0, result.TipDeflectionMeters);
        Assert.True(double.IsPositiveInfinity(result.FactorOfSafety));
        Assert.True(result.MeetsTargetSafetyFactor);
    }

    [Fact]
    public void Analyze_InsufficientStrengthFailsSafetyFactorTarget()
    {
        var result = CantileverBeamAnalysis.Analyze(new CantileverBeamInput(
            1, .02, .01, 200e9, 100, 20e6, 2));

        Assert.False(result.MeetsTargetSafetyFactor);
        Assert.Equal(20d / 30d, result.FactorOfSafety, 8);
    }

    [Fact]
    public void Analyze_ReportsWhenSmallDeflectionAssumptionIsExceeded()
    {
        var result = CantileverBeamAnalysis.Analyze(new CantileverBeamInput(
            1, .02, .01, 1e6, 1000, 250e6));

        Assert.False(result.SmallDeflectionAssumptionSatisfied);
    }

    [Theory]
    [InlineData(0, .02, .01, 200e9, 100, 250e6)]
    [InlineData(1, 0, .01, 200e9, 100, 250e6)]
    [InlineData(1, .02, 0, 200e9, 100, 250e6)]
    [InlineData(1, .02, .01, 0, 100, 250e6)]
    [InlineData(1, .02, .01, 200e9, 100, 0)]
    public void Analyze_RejectsInvalidPhysicalInputs(
        double length, double width, double height, double youngsModulus, double load, double yieldStrength)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CantileverBeamAnalysis.Analyze(
            new CantileverBeamInput(length, width, height, youngsModulus, load, yieldStrength)));
    }

    [Fact]
    public void Analyze_RejectsNonFiniteLoad()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CantileverBeamAnalysis.Analyze(
            new CantileverBeamInput(1, .02, .01, 200e9, double.NaN, 250e6)));
    }
}
