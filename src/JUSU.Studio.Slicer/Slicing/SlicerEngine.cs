using System.Globalization;
using System.Numerics;
using System.Text;
using JUSU.Studio.Core.Scene;
using JUSU.Studio.Core.Geometry;

namespace JUSU.Studio.Slicer.Slicing;

/// <summary>Basic FDM print profile. The first engine supports one perimeter and rectilinear infill.</summary>
public enum InfillPattern
{
    Lines,
    Grid
}

public sealed record PrintProfile
{
    public float LayerHeight { get; init; } = 0.2f;
    public float NozzleDiameter { get; init; } = 0.4f;
    public float FilamentDiameter { get; init; } = 1.75f;
    public float InfillDensity { get; init; } = 0.15f;
    public int BottomSolidLayers { get; init; } = 3;
    public int TopSolidLayers { get; init; } = 3;
    public InfillPattern InfillPattern { get; init; } = InfillPattern.Lines;
    public float PrintSpeed { get; init; } = 45f;
    public float TravelSpeed { get; init; } = 150f;
    public float BedWidth { get; init; } = 220f;
    public float BedDepth { get; init; } = 220f;
    public int NozzleTemperature { get; init; } = 200;
    public int BedTemperature { get; init; } = 60;

    public void Validate()
    {
        if (!float.IsFinite(LayerHeight) || LayerHeight < 0.05f || LayerHeight > 0.8f)
            throw new ArgumentOutOfRangeException(nameof(LayerHeight), "Layer height must be between 0.05 and 0.8 mm.");
        if (!float.IsFinite(NozzleDiameter) || NozzleDiameter < 0.1f || NozzleDiameter > 1.2f)
            throw new ArgumentOutOfRangeException(nameof(NozzleDiameter));
        if (!float.IsFinite(FilamentDiameter) || FilamentDiameter < 1f || FilamentDiameter > 3f)
            throw new ArgumentOutOfRangeException(nameof(FilamentDiameter));
        if (!float.IsFinite(InfillDensity) || InfillDensity < 0f || InfillDensity > 1f)
            throw new ArgumentOutOfRangeException(nameof(InfillDensity));
        if (BottomSolidLayers is < 0 or > 20)
            throw new ArgumentOutOfRangeException(nameof(BottomSolidLayers), "Bottom solid layers must be between 0 and 20.");
        if (TopSolidLayers is < 0 or > 20)
            throw new ArgumentOutOfRangeException(nameof(TopSolidLayers), "Top solid layers must be between 0 and 20.");
        if (!Enum.IsDefined(InfillPattern))
            throw new ArgumentOutOfRangeException(nameof(InfillPattern));
        if (!float.IsFinite(PrintSpeed) || PrintSpeed < 1f || PrintSpeed > 300f)
            throw new ArgumentOutOfRangeException(nameof(PrintSpeed));
        if (!float.IsFinite(TravelSpeed) || TravelSpeed < 1f || TravelSpeed > 500f)
            throw new ArgumentOutOfRangeException(nameof(TravelSpeed));
        if (!float.IsFinite(BedWidth) || !float.IsFinite(BedDepth) || BedWidth <= 0 || BedDepth <= 0)
            throw new ArgumentOutOfRangeException(nameof(BedWidth));
        if (NozzleTemperature is < 0 or > 350 || BedTemperature is < 0 or > 150)
            throw new ArgumentOutOfRangeException(nameof(NozzleTemperature));
    }
}

public sealed record SlicePath(IReadOnlyList<Vector2> Points, bool Closed, bool IsInfill, bool IsSolidSkin = false);
public sealed record SliceLayer(int Index, float Height, IReadOnlyList<SlicePath> Paths);
public sealed record SliceResult(
    IReadOnlyList<SliceLayer> Layers,
    float FilamentLengthMm,
    double EstimatedTimeSeconds,
    float BedOffsetX,
    float BedOffsetY,
    float BedWidth,
    float BedDepth,
    float ModelWidth,
    float ModelDepth,
    float ModelHeight,
    int TriangleCount);

/// <summary>
/// Horizontal-plane triangle slicer. Scene Y is the build axis (the modelling viewport's floor is XZ);
/// exported G-code maps world X/Z to printer X/Y and world Y to printer Z.
/// </summary>
public static class SlicerEngine
{
    private const float JoinTolerance = 0.0001f;
    private const int MaximumLayers = 10_000;
    private const int MaximumTriangles = 2_000_000;
    private readonly record struct Segment(Vector2 A, Vector2 B);
    private readonly record struct PointKey(long X, long Y);

    public static SliceResult Slice(
        IReadOnlyList<SceneObject> objects,
        PrintProfile? profile = null,
        CancellationToken cancellationToken = default) =>
        Slice(objects, profile, MeasurementUnit.Millimeter, cancellationToken);

    public static SliceResult Slice(
        IReadOnlyList<SceneObject> objects,
        PrintProfile? profile,
        MeasurementUnit sceneUnit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(objects);
        profile ??= new PrintProfile();
        profile.Validate();
        if (!Enum.IsDefined(sceneUnit)) throw new ArgumentOutOfRangeException(nameof(sceneUnit));
        var sceneToMillimeters = MeasurementService.Convert(1f, sceneUnit, MeasurementUnit.Millimeter);
        if (objects.Count == 0) throw new InvalidOperationException("Add or import a mesh before slicing.");

        SceneHierarchyService.Validate(objects);
        // Hidden state is inherited through the scene tree; hidden parent branches are excluded.
        var hiddenIds = SceneHierarchyService.GetEffectivelyHiddenIds(objects);
        var printableObjects = objects.Where(item => !hiddenIds.Contains(item.Id)).ToArray();
        if (printableObjects.Length == 0)
            throw new InvalidOperationException("There are no visible objects to slice. Show at least one object first.");
        var worldMatrices = SceneHierarchyService.GetWorldMatrices(objects);

        var triangles = new List<Vector3>();
        foreach (var item in printableObjects)
        {
            var matrix = worldMatrices[item.Id];
            foreach (var vertex in item.Mesh.Vertices)
            {
                var transformed = Vector3.Transform(vertex, matrix) * sceneToMillimeters;
                if (!float.IsFinite(transformed.X) || !float.IsFinite(transformed.Y) || !float.IsFinite(transformed.Z))
                    throw new InvalidDataException($"Object '{item.Name}' contains non-finite geometry.");
                triangles.Add(transformed);
            }
        }
        if (triangles.Count == 0 || triangles.Count % 3 != 0)
            throw new InvalidDataException("The scene does not contain valid triangle geometry.");
        var triangleCount = triangles.Count / 3;
        if (triangleCount > MaximumTriangles)
            throw new InvalidDataException("The scene exceeds the slicer's two-million-triangle limit.");

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var vertex in triangles)
        {
            min = Vector3.Min(min, vertex);
            max = Vector3.Max(max, vertex);
        }
        var width = max.X - min.X;
        var depth = max.Z - min.Z;
        var height = max.Y - min.Y;
        if (height <= 0.0001f) throw new InvalidDataException("The model has no height along the build axis.");
        if (width > profile.BedWidth || depth > profile.BedDepth)
            throw new InvalidDataException($"Model footprint ({width:F1} × {depth:F1} mm) exceeds the {profile.BedWidth:F0} × {profile.BedDepth:F0} mm build plate.");

        var offsetX = profile.BedWidth * 0.5f - (min.X + max.X) * 0.5f;
        var offsetY = profile.BedDepth * 0.5f - (min.Z + max.Z) * 0.5f;
        var layerCount = (int)Math.Ceiling(height / profile.LayerHeight);
        if (layerCount is < 1 or > MaximumLayers)
            throw new InvalidDataException($"The model would require {layerCount} layers; the limit is {MaximumLayers}.");
        if ((long)triangleCount * layerCount > 50_000_000L)
            throw new InvalidDataException("The model is too dense for the selected layer height. Reduce mesh complexity or increase layer height.");

        var layers = new List<SliceLayer>(layerCount);
        var filamentLength = 0f;
        var estimatedSeconds = 0d;
        var extrusionPerMillimetre = profile.NozzleDiameter * profile.LayerHeight /
                                     (MathF.PI * profile.FilamentDiameter * profile.FilamentDiameter * 0.25f);
        var infillSpacing = profile.InfillDensity > 0 ? profile.NozzleDiameter / profile.InfillDensity : float.PositiveInfinity;

        for (var layerIndex = 0; layerIndex < layerCount; layerIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var layerBottom = layerIndex * profile.LayerHeight;
            var layerTop = Math.Min((layerIndex + 1) * profile.LayerHeight, height);
            var plane = min.Y + (layerBottom + layerTop) * 0.5f;
            var segments = IntersectLayer(triangles, plane);
            var contours = JoinSegments(segments);
            if (contours.Count == 0) continue;

            var paths = new List<SlicePath>();
            foreach (var contour in contours)
            {
                paths.Add(new SlicePath(contour, true, false));
                var length = ClosedLength(contour);
                filamentLength += length * extrusionPerMillimetre;
                estimatedSeconds += length / profile.PrintSpeed;
            }

            var isSolidSkinLayer = layerIndex < profile.BottomSolidLayers ||
                                   layerIndex >= layerCount - profile.TopSolidLayers;
            if (isSolidSkinLayer || profile.InfillDensity > 0)
            {
                var layerAngle = layerIndex % 2 == 0 ? MathF.PI / 4f : -MathF.PI / 4f;
                var infillSpacingForPattern = isSolidSkinLayer
                    ? profile.NozzleDiameter * 0.9f
                    : profile.InfillPattern == InfillPattern.Grid ? infillSpacing * 2f : infillSpacing;
                var infill = BuildInfill(contours, infillSpacingForPattern, layerAngle);
                if (!isSolidSkinLayer && profile.InfillPattern == InfillPattern.Grid)
                    infill.AddRange(BuildInfill(contours, infillSpacingForPattern, layerAngle + MathF.PI / 2f));
                foreach (var line in infill)
                {
                    paths.Add(new SlicePath(line, false, true, isSolidSkinLayer));
                    var length = Vector2.Distance(line[0], line[1]);
                    filamentLength += length * extrusionPerMillimetre;
                    estimatedSeconds += length / profile.PrintSpeed;
                }
            }

            estimatedSeconds += paths.Count * 2.0 / profile.TravelSpeed;
            layers.Add(new SliceLayer(layerIndex, layerTop, paths));
        }

        if (layers.Count == 0) throw new InvalidDataException("No closed contours were found. Check that the model is a closed, watertight mesh.");
        return new SliceResult(layers, filamentLength, estimatedSeconds,
            offsetX, offsetY, profile.BedWidth, profile.BedDepth, width, depth, height, triangleCount);
    }

    private static List<Segment> IntersectLayer(IReadOnlyList<Vector3> triangles, float height)
    {
        var result = new List<Segment>();
        Span<Vector2> points = stackalloc Vector2[3];
        for (var i = 0; i < triangles.Count; i += 3)
        {
            var count = 0;
            var a = triangles[i];
            var b = triangles[i + 1];
            var c = triangles[i + 2];
            AddIntersection(a, b, height, points, ref count);
            AddIntersection(b, c, height, points, ref count);
            AddIntersection(c, a, height, points, ref count);
            if (count == 2 && Vector2.DistanceSquared(points[0], points[1]) > JoinTolerance * JoinTolerance)
                result.Add(new Segment(points[0], points[1]));
        }
        return result;
    }

    private static void AddIntersection(Vector3 a, Vector3 b, float height, Span<Vector2> points, ref int count)
    {
        if (!((a.Y <= height && b.Y > height) || (b.Y <= height && a.Y > height))) return;
        var t = (height - a.Y) / (b.Y - a.Y);
        var point = new Vector2(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);
        for (var i = 0; i < count; i++)
            if (Vector2.DistanceSquared(points[i], point) <= JoinTolerance * JoinTolerance) return;
        if (count < points.Length) points[count++] = point;
    }

    private static List<List<Vector2>> JoinSegments(List<Segment> segments)
    {
        var lookup = new Dictionary<PointKey, List<int>>();
        for (var i = 0; i < segments.Count; i++)
        {
            AddLookup(lookup, Key(segments[i].A), i);
            AddLookup(lookup, Key(segments[i].B), i);
        }
        var used = new bool[segments.Count];
        var loops = new List<List<Vector2>>();
        for (var i = 0; i < segments.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var points = new List<Vector2> { segments[i].A, segments[i].B };
            var closed = false;
            for (var step = 0; step < segments.Count; step++)
            {
                var tail = points[^1];
                if (Vector2.DistanceSquared(tail, points[0]) <= JoinTolerance * JoinTolerance)
                {
                    closed = true;
                    points.RemoveAt(points.Count - 1);
                    break;
                }
                if (!lookup.TryGetValue(Key(tail), out var candidates)) break;
                var nextIndex = -1;
                var nextPoint = default(Vector2);
                foreach (var candidate in candidates)
                {
                    if (used[candidate]) continue;
                    var segment = segments[candidate];
                    if (Vector2.DistanceSquared(segment.A, tail) <= JoinTolerance * JoinTolerance)
                    {
                        nextIndex = candidate; nextPoint = segment.B; break;
                    }
                    if (Vector2.DistanceSquared(segment.B, tail) <= JoinTolerance * JoinTolerance)
                    {
                        nextIndex = candidate; nextPoint = segment.A; break;
                    }
                }
                if (nextIndex < 0) break;
                used[nextIndex] = true;
                points.Add(nextPoint);
            }
            if (closed && points.Count >= 3) loops.Add(points);
        }
        return loops;
    }

    private static List<List<Vector2>> BuildInfill(IReadOnlyList<List<Vector2>> contours, float spacing, float angle)
    {
        var cosine = MathF.Cos(angle);
        var sine = MathF.Sin(angle);
        var minV = float.PositiveInfinity;
        var maxV = float.NegativeInfinity;
        foreach (var loop in contours)
            foreach (var point in loop)
            {
                var v = -sine * point.X + cosine * point.Y;
                minV = Math.Min(minV, v);
                maxV = Math.Max(maxV, v);
            }
        var first = MathF.Ceiling(minV / spacing) * spacing;
        var count = Math.Min(20_000, (int)Math.Ceiling((maxV - first) / spacing));
        var paths = new List<List<Vector2>>();
        for (var lineIndex = 0; lineIndex <= count; lineIndex++)
        {
            var v = first + lineIndex * spacing;
            var intersections = new List<float>();
            foreach (var loop in contours)
            {
                for (var i = 0; i < loop.Count; i++)
                {
                    var a = loop[i];
                    var b = loop[(i + 1) % loop.Count];
                    var av = -sine * a.X + cosine * a.Y;
                    var bv = -sine * b.X + cosine * b.Y;
                    if (!((av <= v && bv > v) || (bv <= v && av > v))) continue;
                    var t = (v - av) / (bv - av);
                    var u = (a.X + (b.X - a.X) * t) * cosine +
                            (a.Y + (b.Y - a.Y) * t) * sine;
                    intersections.Add(u);
                }
            }
            intersections.Sort();
            for (var i = 0; i + 1 < intersections.Count; i += 2)
            {
                var u0 = intersections[i];
                var u1 = intersections[i + 1];
                if (u1 - u0 < spacing * 0.15f) continue;
                var p0 = new Vector2(u0 * cosine - v * sine, u0 * sine + v * cosine);
                var p1 = new Vector2(u1 * cosine - v * sine, u1 * sine + v * cosine);
                paths.Add([p0, p1]);
            }
        }
        return paths;
    }

    private static float ClosedLength(IReadOnlyList<Vector2> points)
    {
        var length = 0f;
        for (var i = 0; i < points.Count; i++)
            length += Vector2.Distance(points[i], points[(i + 1) % points.Count]);
        return length;
    }

    private static PointKey Key(Vector2 point) =>
        new((long)Math.Round(point.X / JoinTolerance), (long)Math.Round(point.Y / JoinTolerance));

    private static void AddLookup(Dictionary<PointKey, List<int>> lookup, PointKey key, int index)
    {
        if (!lookup.TryGetValue(key, out var list)) lookup[key] = list = [];
        list.Add(index);
    }
}

public static class GCodeExporter
{
    public static async Task WriteAsync(Stream destination, SliceResult result, PrintProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();
        await using var writer = new StreamWriter(destination, new UTF8Encoding(false), 65536, leaveOpen: true);
        var culture = CultureInfo.InvariantCulture;
        var extrusion = 0f;
        var extrusionPerMillimetre = profile.NozzleDiameter * profile.LayerHeight /
                                     (MathF.PI * profile.FilamentDiameter * profile.FilamentDiameter * 0.25f);
        await writer.WriteLineAsync("; JUSU Studio generated G-code");
        await writer.WriteLineAsync("; Review printer compatibility and bed origin before printing.");
        await writer.WriteLineAsync(FormattableString.Invariant($"; Layers: {result.Layers.Count}"));
        await writer.WriteLineAsync(FormattableString.Invariant($"; Estimated filament: {result.FilamentLengthMm / 1000f:F2} m"));
        await writer.WriteLineAsync(FormattableString.Invariant($"; Estimated time: {result.EstimatedTimeSeconds / 60d:F1} min"));
        await writer.WriteLineAsync("G21 ; millimetres");
        await writer.WriteLineAsync("G90 ; absolute positioning");
        await writer.WriteLineAsync("M82 ; absolute extrusion");
        await writer.WriteLineAsync(FormattableString.Invariant($"M104 S{profile.NozzleTemperature}"));
        await writer.WriteLineAsync(FormattableString.Invariant($"M140 S{profile.BedTemperature}"));
        await writer.WriteLineAsync("G28 ; home all axes");
        await writer.WriteLineAsync(FormattableString.Invariant($"M190 S{profile.BedTemperature}"));
        await writer.WriteLineAsync(FormattableString.Invariant($"M109 S{profile.NozzleTemperature}"));
        await writer.WriteLineAsync("G92 E0");

        foreach (var layer in result.Layers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await writer.WriteLineAsync(FormattableString.Invariant($";LAYER:{layer.Index}"));
            await writer.WriteLineAsync(FormattableString.Invariant($"G0 Z{layer.Height:F3} F{profile.TravelSpeed * 60f:F0}"));
            foreach (var path in layer.Paths)
            {
                if (path.Points.Count < 2) continue;
                var first = path.Points[0];
                await writer.WriteLineAsync(FormattableString.Invariant(
                    $"G0 X{first.X + result.BedOffsetX:F3} Y{first.Y + result.BedOffsetY:F3} F{profile.TravelSpeed * 60f:F0}"));
                var previous = first;
                var pointCount = path.Closed ? path.Points.Count + 1 : path.Points.Count;
                for (var i = 1; i < pointCount; i++)
                {
                    var current = path.Points[i % path.Points.Count];
                    var distance = Vector2.Distance(previous, current);
                    extrusion += distance * extrusionPerMillimetre;
                    await writer.WriteLineAsync(FormattableString.Invariant(
                        $"G1 X{current.X + result.BedOffsetX:F3} Y{current.Y + result.BedOffsetY:F3} E{extrusion:F5} F{profile.PrintSpeed * 60f:F0}"));
                    previous = current;
                }
            }
        }
        await writer.WriteLineAsync("M104 S0");
        await writer.WriteLineAsync("M140 S0");
        await writer.WriteLineAsync("M84");
        await writer.FlushAsync(cancellationToken);
    }
}
