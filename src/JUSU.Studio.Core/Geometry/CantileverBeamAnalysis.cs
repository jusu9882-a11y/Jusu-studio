namespace JUSU.Studio.Core.Geometry;

/// <summary>Inputs for a prismatic, fixed-free cantilever with a transverse point load at its tip. SI units.</summary>
public sealed record CantileverBeamInput(
    double LengthMeters,
    double WidthMeters,
    double HeightMeters,
    double YoungsModulusPascals,
    double TipLoadNewtons,
    double YieldStrengthPascals,
    double SafetyFactorTarget = 1.5);

/// <summary>Linear-elastic Euler-Bernoulli beam response in SI units.</summary>
public sealed record CantileverBeamResult(
    double SecondMomentOfAreaM4,
    double MaximumBendingMomentNewtonMeters,
    double MaximumBendingStressPascals,
    double TipDeflectionMeters,
    double FixedSupportReactionNewtons,
    double FactorOfSafety,
    bool MeetsTargetSafetyFactor,
    bool SmallDeflectionAssumptionSatisfied);

/// <summary>
/// Analytical 1D beam calculator. It is not a 3D finite-element solver and assumes
/// a homogeneous, isotropic, prismatic rectangular beam, small strain, linear elasticity,
/// a perfectly fixed root, and a transverse point load at the free tip.
/// </summary>
public static class CantileverBeamAnalysis
{
    public static CantileverBeamResult Analyze(CantileverBeamInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        RequirePositiveFinite(input.LengthMeters, nameof(input.LengthMeters));
        RequirePositiveFinite(input.WidthMeters, nameof(input.WidthMeters));
        RequirePositiveFinite(input.HeightMeters, nameof(input.HeightMeters));
        RequirePositiveFinite(input.YoungsModulusPascals, nameof(input.YoungsModulusPascals));
        RequirePositiveFinite(input.YieldStrengthPascals, nameof(input.YieldStrengthPascals));
        RequirePositiveFinite(input.SafetyFactorTarget, nameof(input.SafetyFactorTarget));
        if (!double.IsFinite(input.TipLoadNewtons))
            throw new ArgumentOutOfRangeException(nameof(input.TipLoadNewtons), "Load must be finite.");

        var inertia = input.WidthMeters * Math.Pow(input.HeightMeters, 3) / 12d;
        var moment = Math.Abs(input.TipLoadNewtons) * input.LengthMeters;
        var stress = moment * (input.HeightMeters / 2d) / inertia;
        var deflection = Math.Abs(input.TipLoadNewtons) * Math.Pow(input.LengthMeters, 3)
            / (3d * input.YoungsModulusPascals * inertia);
        var factorOfSafety = stress == 0 ? double.PositiveInfinity : input.YieldStrengthPascals / stress;

        if (!double.IsFinite(inertia) || inertia <= 0 ||
            !double.IsFinite(moment) || !double.IsFinite(stress) ||
            !double.IsFinite(deflection) || double.IsNaN(factorOfSafety))
            throw new ArgumentOutOfRangeException(nameof(input), "The requested beam case exceeds the supported numeric range.");

        return new CantileverBeamResult(
            inertia,
            moment,
            stress,
            deflection,
            Math.Abs(input.TipLoadNewtons),
            factorOfSafety,
            factorOfSafety >= input.SafetyFactorTarget,
            deflection <= input.LengthMeters * 0.1d);
    }

    private static void RequirePositiveFinite(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0)
            throw new ArgumentOutOfRangeException(name, "Value must be positive and finite.");
    }
}
