using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using JUSU.Studio.Slicer.Slicing;
using JUSU.Studio.Core.Geometry;

namespace JUSU.Studio.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    [ObservableProperty]
    private string activeWorkspace = "Build";

    [ObservableProperty]
    private string projectStatus = "No project open";

    [ObservableProperty]
    private string layerHeight = "0.20";

    [ObservableProperty]
    private string nozzleDiameter = "0.40";

    [ObservableProperty]
    private string filamentDiameter = "1.75";

    [ObservableProperty]
    private string infillDensity = "15";

    [ObservableProperty]
    private string bottomSolidLayers = "3";

    [ObservableProperty]
    private string topSolidLayers = "3";

    [ObservableProperty]
    private string selectedInfillPattern = nameof(InfillPattern.Lines);

    public string[] InfillPatterns { get; } = Enum.GetNames<InfillPattern>();

    [ObservableProperty]
    private string printSpeed = "45";

    [ObservableProperty]
    private string travelSpeed = "150";

    [ObservableProperty]
    private string bedWidth = "220";

    [ObservableProperty]
    private string bedDepth = "220";

    [ObservableProperty]
    private string nozzleTemperature = "200";

    [ObservableProperty]
    private string bedTemperature = "60";

    [ObservableProperty] private string selectedObjectName = "";
    [ObservableProperty] private string materialRed = "0.28";
    [ObservableProperty] private string materialGreen = "0.68";
    [ObservableProperty] private string materialBlue = "0.88";
    [ObservableProperty] private string materialMetallic = "0";
    [ObservableProperty] private string materialRoughness = "0.65";

    [ObservableProperty] private string selectedMeasurementUnit = nameof(MeasurementUnit.Millimeter);
    [ObservableProperty] private string selectedSceneUnit = nameof(MeasurementUnit.Millimeter);
    [ObservableProperty] private string measurementDimensions = "—";
    [ObservableProperty] private string measurementCenter = "—";
    [ObservableProperty] private string measurementDiagonal = "—";
    [ObservableProperty] private string measurementSurfaceArea = "—";
    [ObservableProperty] private string measurementEnclosedVolume = "—";
    [ObservableProperty] private string measurementSolidStatus = "—";
    [ObservableProperty] private string beamLengthMeters = "1";
    [ObservableProperty] private string beamWidthMeters = "0.02";
    [ObservableProperty] private string beamHeightMeters = "0.01";
    [ObservableProperty] private string beamYoungsModulusPascals = "200000000000";
    [ObservableProperty] private string beamTipLoadNewtons = "100";
    [ObservableProperty] private string beamYieldStrengthPascals = "250000000";
    [ObservableProperty] private string beamSafetyFactorTarget = "1.5";
    [ObservableProperty] private string beamAnalysisResult = "Enter SI values and run the cantilever analysis.";
    [ObservableProperty] private string measurementVertexCount = "—";
    [ObservableProperty] private string pointToPointDistance = "No points selected";
    [ObservableProperty] private string pointMeasurementStatus = "Start measuring, then click two mesh vertices.";

    public string[] MeasurementUnits { get; } = Enum.GetNames<MeasurementUnit>();
    [ObservableProperty] private string groupName = "Group 1";
    [ObservableProperty] private string selectedParentObjectName = "";
    public string[] ParentObjectNames { get; set; } = [];
    [ObservableProperty] private bool gridSnappingEnabled;
    [ObservableProperty] private string selectedGridSnapIncrement = "1";
    public string[] GridSnapIncrements { get; } = ["0.1", "0.25", "0.5", "1", "2", "5", "10"];
    [ObservableProperty] private string selectedConstructionPlane = "XY";
    [ObservableProperty] private string constructionPlaneOffset = "0";
    public string[] ConstructionPlanes { get; } = ["XY", "XZ", "YZ"];
    [ObservableProperty] private string customPlaneOriginX = "0";
    [ObservableProperty] private string customPlaneOriginY = "0";
    [ObservableProperty] private string customPlaneOriginZ = "0";
    [ObservableProperty] private string customPlaneNormalX = "0";
    [ObservableProperty] private string customPlaneNormalY = "0";
    [ObservableProperty] private string customPlaneNormalZ = "1";
    [ObservableProperty] private string placementX = "0";
    [ObservableProperty] private string placementY = "0";
    [ObservableProperty] private string placementZ = "0";
    [ObservableProperty] private string workPlaneNameInput = "Work Plane";
    [ObservableProperty] private string selectedWorkPlaneName = "";
    public string[] WorkPlaneNames { get; set; } = [];

    [ObservableProperty] private string dimensionX = "10";
    [ObservableProperty] private string dimensionY = "10";
    [ObservableProperty] private string dimensionZ = "10";
    [ObservableProperty] private string selectedAlignmentAxis = nameof(EngineeringAxis.X);
    [ObservableProperty] private string selectedMovingAnchor = nameof(BoundsAnchor.Center);
    [ObservableProperty] private string selectedReferenceAnchor = nameof(BoundsAnchor.Center);
    public string[] EngineeringAxes { get; } = Enum.GetNames<EngineeringAxis>();
    public string[] BoundsAnchors { get; } = Enum.GetNames<BoundsAnchor>();

    [ObservableProperty] private string selectedTransformSpace = "World";
    public string[] TransformSpaces { get; } = ["World", "Local", "Work Plane"];

    [ObservableProperty] private string positionX = "0";
    [ObservableProperty] private string positionY = "0";
    [ObservableProperty] private string positionZ = "0";
    [ObservableProperty] private string rotationX = "0";
    [ObservableProperty] private string rotationY = "0";
    [ObservableProperty] private string rotationZ = "0";
    [ObservableProperty] private string scaleX = "1";
    [ObservableProperty] private string scaleY = "1";
    [ObservableProperty] private string scaleZ = "1";

    public string[] Workspaces { get; } = ["Build", "Scene", "Print"];

    public bool TryCreatePrintProfile(out PrintProfile profile, out string error)
    {
        profile = new PrintProfile();
        error = string.Empty;

        if (!TryFloat(LayerHeight, "Layer height", out var layer, out error) ||
            !TryFloat(NozzleDiameter, "Nozzle diameter", out var nozzle, out error) ||
            !TryFloat(FilamentDiameter, "Filament diameter", out var filament, out error) ||
            !TryFloat(InfillDensity, "Infill density", out var infillPercent, out error) ||
            !TryInt(BottomSolidLayers, "Bottom solid layers", out var bottomLayers, out error) ||
            !TryInt(TopSolidLayers, "Top solid layers", out var topLayers, out error) ||
            !TryFloat(PrintSpeed, "Print speed", out var speed, out error) ||
            !TryFloat(TravelSpeed, "Travel speed", out var travel, out error) ||
            !TryFloat(BedWidth, "Bed width", out var width, out error) ||
            !TryFloat(BedDepth, "Bed depth", out var depth, out error) ||
            !TryInt(NozzleTemperature, "Nozzle temperature", out var nozzleTemp, out error) ||
            !TryInt(BedTemperature, "Bed temperature", out var bedTemp, out error))
            return false;

        profile = new PrintProfile
        {
            LayerHeight = layer,
            NozzleDiameter = nozzle,
            FilamentDiameter = filament,
            InfillDensity = infillPercent / 100f,
            BottomSolidLayers = bottomLayers,
            TopSolidLayers = topLayers,
            InfillPattern = Enum.Parse<InfillPattern>(SelectedInfillPattern, ignoreCase: false),
            PrintSpeed = speed,
            TravelSpeed = travel,
            BedWidth = width,
            BedDepth = depth,
            NozzleTemperature = nozzleTemp,
            BedTemperature = bedTemp
        };

        try
        {
            profile.Validate();
            if (infillPercent is < 0 or > 100)
                throw new ArgumentOutOfRangeException(nameof(InfillDensity), "Infill density must be between 0 and 100 percent.");
            return true;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool TryFloat(string value, string label, out float result, out string error)
    {
        error = string.Empty;
        if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && float.IsFinite(result))
            return true;
        error = $"{label} must be a valid number (use a dot for decimals).";
        return false;
    }

    private static bool TryInt(string value, string label, out int result, out string error)
    {
        error = string.Empty;
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
            return true;
        error = $"{label} must be a whole number.";
        return false;
    }
}
