using Avalonia.Controls;
using Avalonia.Interactivity;
using JUSU.Studio.App.ViewModels;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using JUSU.Studio.Slicer.Slicing;
using Avalonia.Platform.Storage;
using System.Numerics;
using System.Globalization;

namespace JUSU.Studio.App.Views;

public partial class MainWindow : Window
{
    private bool _refreshingSceneUi;
    private static readonly FilePickerFileType MeshImportFileType = new("3D Mesh (OBJ/STL/PLY/GLB/3MF)")
    {
        Patterns = ["*.obj", "*.stl", "*.ply", "*.glb", "*.3mf"]
    };
    private static readonly FilePickerFileType ObjExportFileType = new("Wavefront OBJ")
    {
        Patterns = ["*.obj"]
    };
    private static readonly FilePickerFileType StlExportFileType = new("STL Mesh")
    {
        Patterns = ["*.stl"]
    };
    private static readonly FilePickerFileType GlbExportFileType = new("glTF Binary")
    {
        Patterns = ["*.glb"]
    };
    private static readonly FilePickerFileType PlyExportFileType = new("Stanford PLY (ASCII)")
    {
        Patterns = ["*.ply"]
    };
    private static readonly FilePickerFileType ThreeMfExportFileType = new("3D Manufacturing Format")
    {
        Patterns = ["*.3mf"]
    };
    private static readonly FilePickerFileType GCodeFileType = new("G-code")
    {
        Patterns = ["*.gcode", "*.gco"]
    };
    private static readonly FilePickerFileType JusuProjectFileType = new("JUSU Studio Project")
    {
        Patterns = ["*.jusu"]
    };

    public MainWindow()
    {
        InitializeComponent();
        RunBeamAnalysisButton.Click += RunBeamAnalysis_Click;
        ApplyMaterialButton.Click += ApplyMaterial_Click;
        GridSnapCheckBox.Click += GridSnap_Changed;
        GridSnapIncrementSelector.SelectionChanged += GridSnapIncrement_SelectionChanged;
        Viewport.SceneChanged += (_, _) => RefreshObjectSelector();
        Viewport.DistanceMeasurementChanged += (_, _) => SyncTwoPointMeasurement();
        Viewport.ConstructionPointPlaced += point =>
        {
            if (DataContext is MainWindowViewModel vm)
                vm.ProjectStatus = $"Selection placed at {point.X:0.###}, {point.Y:0.###}, {point.Z:0.###} {UnitSuffix(Viewport.SceneUnit)}.";
        };
        RefreshObjectSelector();
        ApplyWorkspace("Build");
    }

    private void RefreshObjectSelector()
    {
        _refreshingSceneUi = true;
        if (DataContext is MainWindowViewModel vm)
        {
            vm.SelectedSceneUnit = Viewport.SceneUnit.ToString();
            vm.GridSnappingEnabled = Viewport.GridSnappingEnabled;
            vm.SelectedGridSnapIncrement = Viewport.GridSnapIncrement.ToString("0.###", CultureInfo.InvariantCulture);
            vm.WorkPlaneNames = Viewport.WorkPlanes.Select(item => item.Name).ToArray();
            vm.SelectedWorkPlaneName = Viewport.ActiveWorkPlane?.Name ?? Viewport.WorkPlanes.FirstOrDefault()?.Name ?? string.Empty;
            vm.ParentObjectNames = Viewport.ParentObjectNames.ToArray();
            vm.SelectedParentObjectName = Viewport.SelectedParentName ?? string.Empty;
        }
        var names = Viewport.ObjectNames;
        ObjectSelector.ItemsSource = names;
        ObjectSelector.SelectedIndex = Viewport.SelectedObjectIndex;
        HierarchyList.ItemsSource = Viewport.HierarchyRows;
        var hierarchyIndices = Viewport.HierarchyRowObjectIndices;
        var selectedRow = hierarchyIndices.ToList().FindIndex(index => index == Viewport.SelectedObjectIndex);
        HierarchyList.SelectedIndex = selectedRow;
        HierarchyCount.Text = $"{Viewport.ObjectCount} OBJECT{(Viewport.ObjectCount == 1 ? "" : "S")}  ·  {Viewport.SelectionCount} SELECTED  ·  {Viewport.TriangleCount:N0} TRIANGLES  ·  {Viewport.VertexCount:N0} VERTICES";
        _refreshingSceneUi = false;
        SyncTransformInspector();
        SyncMeasurementInspector();
    }

    private void SyncTransformInspector()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.SelectedObjectName = Viewport.SelectedObjectName ?? string.Empty;
        if (Viewport.SelectedObjectIndex >= 0 && Viewport.SelectedObjectIndex < Viewport.SceneObjects.Count)
        {
            var material = Viewport.SceneObjects[Viewport.SelectedObjectIndex].Material;
            vm.MaterialRed = material.BaseColor.X.ToString("0.###", CultureInfo.InvariantCulture);
            vm.MaterialGreen = material.BaseColor.Y.ToString("0.###", CultureInfo.InvariantCulture);
            vm.MaterialBlue = material.BaseColor.Z.ToString("0.###", CultureInfo.InvariantCulture);
            vm.MaterialMetallic = material.Metallic.ToString("0.###", CultureInfo.InvariantCulture);
            vm.MaterialRoughness = material.Roughness.ToString("0.###", CultureInfo.InvariantCulture);
        }
        if (!string.IsNullOrWhiteSpace(Viewport.SelectedGroupName))
            vm.GroupName = Viewport.SelectedGroupName;
        if (Viewport.SelectedTransform is not { } transform || Viewport.SelectedObjectId is not { } selectedId) return;
        SceneTransform worldTransform;
        try
        {
            worldTransform = SceneHierarchyService.GetWorldTransform(Viewport.SceneObjects, selectedId);
        }
        catch (InvalidOperationException ex)
        {
            vm.ProjectStatus = $"World transform inspector unavailable: {ex.Message}";
            worldTransform = transform;
        }
        var inspectorPosition = vm.SelectedTransformSpace switch
        {
            "Local" => transform.Position,
            "Work Plane" when Viewport.ActiveWorkPlane is { } workPlane =>
                CoordinateFrameService.WorldPointToLocal(worldTransform.Position, CoordinateFrameService.FromWorkPlane(workPlane)),
            _ => worldTransform.Position
        };
        var inspectorRotation = vm.SelectedTransformSpace == "Local" ? transform.RotationDegrees : worldTransform.RotationDegrees;
        var inspectorScale = vm.SelectedTransformSpace == "Local" ? transform.Scale : worldTransform.Scale;
        vm.PositionX = inspectorPosition.X.ToString("0.###", CultureInfo.InvariantCulture);
        vm.PositionY = inspectorPosition.Y.ToString("0.###", CultureInfo.InvariantCulture);
        vm.PositionZ = inspectorPosition.Z.ToString("0.###", CultureInfo.InvariantCulture);
        vm.RotationX = inspectorRotation.X.ToString("0.###", CultureInfo.InvariantCulture);
        vm.RotationY = inspectorRotation.Y.ToString("0.###", CultureInfo.InvariantCulture);
        vm.RotationZ = inspectorRotation.Z.ToString("0.###", CultureInfo.InvariantCulture);
        vm.ScaleX = inspectorScale.X.ToString("0.###", CultureInfo.InvariantCulture);
        vm.ScaleY = inspectorScale.Y.ToString("0.###", CultureInfo.InvariantCulture);
        vm.ScaleZ = inspectorScale.Z.ToString("0.###", CultureInfo.InvariantCulture);
    }


    private void SyncMeasurementInspector()
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        var selectedIndex = Viewport.SelectedObjectIndex;
        var objects = Viewport.SceneObjects;
        if (selectedIndex < 0 || selectedIndex >= objects.Count)
        {
            vm.MeasurementDimensions = "—";
            vm.MeasurementCenter = "—";
            vm.MeasurementDiagonal = "—";
            vm.MeasurementSurfaceArea = "—";
            vm.MeasurementEnclosedVolume = "—";
            vm.MeasurementSolidStatus = "—";
            vm.MeasurementVertexCount = "—";
            return;
        }

        try
        {
            var measurement = MeasurementService.Measure(objects, objects[selectedIndex].Id);
            var physical = MeasurementService.MeasurePhysicalProperties(objects, objects[selectedIndex].Id);
            if (!Enum.TryParse<MeasurementUnit>(vm.SelectedMeasurementUnit, out var unit))
                unit = MeasurementUnit.Millimeter;

            float Convert(float value) => MeasurementService.Convert(value, Viewport.SceneUnit, unit);
            var dimensions = measurement.Dimensions;
            var center = measurement.Center;
            vm.MeasurementDimensions = $"{Convert(dimensions.X):0.###} × {Convert(dimensions.Y):0.###} × {Convert(dimensions.Z):0.###} {UnitSuffix(unit)}";
            vm.MeasurementCenter = $"{Convert(center.X):0.###}, {Convert(center.Y):0.###}, {Convert(center.Z):0.###} {UnitSuffix(unit)}";
            vm.MeasurementDiagonal = $"{Convert(measurement.BoundingBoxDiagonal):0.###} {UnitSuffix(unit)}";
            var area = MeasurementService.ConvertArea(physical.SurfaceArea, Viewport.SceneUnit, unit);
            vm.MeasurementSurfaceArea = $"{area:0.###} {UnitSuffix(unit)}²";
            vm.MeasurementEnclosedVolume = physical.EnclosedVolume is { } volume
                ? $"{MeasurementService.ConvertVolume(volume, Viewport.SceneUnit, unit):0.###} {UnitSuffix(unit)}³"
                : "Unavailable — mesh is not a validated closed solid";
            vm.MeasurementSolidStatus = physical.IsClosedSolid
                ? "Closed solid checks passed (not a self-intersection proof)"
                : "Open or invalid mesh — volume withheld";
            vm.MeasurementVertexCount = measurement.VertexCount.ToString("N0", CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException)
        {
            vm.MeasurementDimensions = "Unavailable";
            vm.MeasurementCenter = "Unavailable";
            vm.MeasurementDiagonal = "Unavailable";
            vm.MeasurementSurfaceArea = "Unavailable";
            vm.MeasurementEnclosedVolume = "Unavailable";
            vm.MeasurementSolidStatus = "Unavailable";
            vm.MeasurementVertexCount = "Unavailable";
            vm.ProjectStatus = $"Measurement unavailable: {ex.Message}";
        }
    }

    private void SyncTwoPointMeasurement()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var points = Viewport.DistanceMeasurementPoints;
        if (!Viewport.IsDistanceMeasureMode)
        {
            vm.PointMeasurementStatus = "Start measuring, then click two mesh vertices."; 
            vm.PointToPointDistance = "No points selected";
            return;
        }
        if (points.Count == 0)
        {
            vm.PointMeasurementStatus = "Select the first mesh vertex.";
            vm.PointToPointDistance = "Waiting for point 1";
            return;
        }
        if (points.Count == 1)
        {
            vm.PointMeasurementStatus = "Point 1 captured. Select the second mesh vertex.";
            vm.PointToPointDistance = "Waiting for point 2";
            return;
        }
        if (!Enum.TryParse<MeasurementUnit>(vm.SelectedMeasurementUnit, out var unit))
            unit = MeasurementUnit.Millimeter;
        var distance = MeasurementService.Distance(points[0], points[1]);
        var converted = MeasurementService.Convert(distance, Viewport.SceneUnit, unit);
        vm.PointMeasurementStatus = "Two vertices selected. Click again to begin a new measurement.";
        vm.PointToPointDistance = $"{converted:0.###} {UnitSuffix(unit)}";
    }

    private void MeasureTwoPoints_Click(object? sender, RoutedEventArgs e)
    {
        var enable = !Viewport.IsDistanceMeasureMode;
        Viewport.SetDistanceMeasureMode(enable);
        MeasureTwoPointsButton.Content = enable ? "Stop Measuring" : "Measure Two Points";
        SyncTwoPointMeasurement();
        if (DataContext is MainWindowViewModel vm)
            vm.ProjectStatus = enable
                ? "Distance measurement active: click two points on visible mesh surfaces."
                : "Distance measurement stopped."; 
    }

    private static string UnitSuffix(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Millimeter => "mm",
        MeasurementUnit.Centimeter => "cm",
        MeasurementUnit.Meter => "m",
        MeasurementUnit.Inch => "in",
        MeasurementUnit.Foot => "ft",
        _ => "units"
    };

    private void SceneUnit_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingSceneUi || DataContext is not MainWindowViewModel vm) return;
        if (!Enum.TryParse<MeasurementUnit>(vm.SelectedSceneUnit, out var unit)) return;
        try
        {
            Viewport.ChangeSceneUnit(unit);
            SyncMeasurementInspector();
            SyncTwoPointMeasurement();
            vm.ProjectStatus = $"Scene converted to {unit}; physical model dimensions preserved.";
        }
        catch (Exception ex)
        {
            vm.ProjectStatus = $"Could not change scene unit: {ex.Message}";
            vm.SelectedSceneUnit = Viewport.SceneUnit.ToString();
        }
    }

    private ConstructionWorkPlane? FindSelectedWorkPlane(MainWindowViewModel vm) =>
        Viewport.WorkPlanes.FirstOrDefault(item => string.Equals(item.Name, vm.SelectedWorkPlaneName, StringComparison.Ordinal));

    private void CreateWorkPlane_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!TryReadVector(vm.CustomPlaneOriginX, vm.CustomPlaneOriginY, vm.CustomPlaneOriginZ, out var origin) ||
            !TryReadVector(vm.CustomPlaneNormalX, vm.CustomPlaneNormalY, vm.CustomPlaneNormalZ, out var normal))
        {
            vm.ProjectStatus = "Work-plane origin and normal must contain finite numeric coordinates.";
            return;
        }
        try
        {
            var plane = Viewport.CreateWorkPlane(vm.WorkPlaneNameInput, origin, normal);
            vm.SelectedWorkPlaneName = plane.Name;
            vm.ProjectStatus = $"Created work plane '{plane.Name}'.";
            RefreshObjectSelector();
            vm.SelectedWorkPlaneName = plane.Name;
        }
        catch (Exception ex) { vm.ProjectStatus = $"Could not create work plane: {ex.Message}"; }
    }

    private void ActivateWorkPlane_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var plane = FindSelectedWorkPlane(vm);
        if (plane is null) { vm.ProjectStatus = "Select a work plane first."; return; }
        try
        {
            if (Viewport.ActivateWorkPlane(plane.Id))
            {
                vm.ProjectStatus = $"Active work plane: {plane.Name}.";
                RefreshObjectSelector();
            }
        }
        catch (Exception ex) { vm.ProjectStatus = ex.Message; }
    }

    private void RenameWorkPlane_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var plane = FindSelectedWorkPlane(vm);
        if (plane is null) { vm.ProjectStatus = "Select a work plane first."; return; }
        try
        {
            if (Viewport.RenameWorkPlane(plane.Id, vm.WorkPlaneNameInput))
            {
                vm.SelectedWorkPlaneName = vm.WorkPlaneNameInput.Trim();
                vm.ProjectStatus = $"Renamed work plane to '{vm.SelectedWorkPlaneName}'.";
                RefreshObjectSelector();
                vm.SelectedWorkPlaneName = vm.WorkPlaneNameInput.Trim();
            }
        }
        catch (Exception ex) { vm.ProjectStatus = $"Could not rename work plane: {ex.Message}"; }
    }

    private void ToggleWorkPlaneVisibility_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var plane = FindSelectedWorkPlane(vm);
        if (plane is null) { vm.ProjectStatus = "Select a work plane first."; return; }
        var visible = !plane.IsVisible;
        try
        {
            Viewport.SetWorkPlaneVisibility(plane.Id, visible);
            vm.ProjectStatus = visible ? $"Work plane '{plane.Name}' shown." : $"Work plane '{plane.Name}' hidden.";
            RefreshObjectSelector();
            vm.SelectedWorkPlaneName = plane.Name;
        }
        catch (Exception ex) { vm.ProjectStatus = ex.Message; }
    }

    private void DeleteWorkPlane_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var plane = FindSelectedWorkPlane(vm);
        if (plane is null) { vm.ProjectStatus = "Select a work plane first."; return; }
        if (Viewport.DeleteWorkPlane(plane.Id))
        {
            vm.ProjectStatus = $"Deleted work plane '{plane.Name}'.";
            RefreshObjectSelector();
        }
    }

    private void ApplyExactDimensions_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!TryVector(vm.DimensionX, vm.DimensionY, vm.DimensionZ, "Dimensions", out var dimensions, out var error))
        {
            vm.ProjectStatus = error;
            return;
        }
        try
        {
            Viewport.SetSelectedDimensions(dimensions);
            vm.ProjectStatus = $"Exact local dimensions applied: {dimensions.X:0.###} × {dimensions.Y:0.###} × {dimensions.Z:0.###} {UnitSuffix(Viewport.SceneUnit)}.";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            vm.ProjectStatus = ex.Message;
        }
    }

    private void AlignSelectedBounds_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!Enum.TryParse<EngineeringAxis>(vm.SelectedAlignmentAxis, out var axis) ||
            !Enum.TryParse<BoundsAnchor>(vm.SelectedMovingAnchor, out var movingAnchor) ||
            !Enum.TryParse<BoundsAnchor>(vm.SelectedReferenceAnchor, out var referenceAnchor))
        {
            vm.ProjectStatus = "Choose a valid alignment axis and bounds anchors.";
            return;
        }
        try
        {
            Viewport.AlignSelectedBounds(axis, movingAnchor, referenceAnchor);
            vm.ProjectStatus = $"Aligned active object {movingAnchor} to reference object {referenceAnchor} on {axis}.";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            vm.ProjectStatus = ex.Message;
        }
    }

    private void SnapSelectedPosition_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!float.TryParse(vm.SelectedGridSnapIncrement, NumberStyles.Float, CultureInfo.InvariantCulture, out var increment) ||
            !float.IsFinite(increment) || increment <= 0)
        {
            vm.ProjectStatus = "Grid increment must be a positive finite number.";
            return;
        }
        try
        {
            Viewport.SnapSelectedPosition(increment);
            vm.ProjectStatus = $"Selected object position snapped to {increment:0.###} {UnitSuffix(Viewport.SceneUnit)} grid.";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            vm.ProjectStatus = ex.Message;
        }
    }

    private void AlignSelectionToPlane_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!Enum.TryParse<ConstructionPlane>(vm.SelectedConstructionPlane, out var plane))
        {
            vm.ProjectStatus = "Choose a valid construction plane.";
            return;
        }
        if (!float.TryParse(vm.ConstructionPlaneOffset, NumberStyles.Float, CultureInfo.InvariantCulture, out var offset) || !float.IsFinite(offset))
        {
            vm.ProjectStatus = "Plane offset must be a finite number.";
            return;
        }
        if (Viewport.SelectionCount == 0)
        {
            vm.ProjectStatus = "Select one or more objects before aligning to a construction plane.";
            return;
        }
        try
        {
            if (!Viewport.AlignSelectionToConstructionPlane(plane, offset))
            {
                vm.ProjectStatus = "Alignment blocked: selection contains a locked object.";
                return;
            }
            vm.ProjectStatus = $"Selection origins aligned to {plane} plane at {offset:0.###} {UnitSuffix(Viewport.SceneUnit)}.";
        }
        catch (Exception ex)
        {
            vm.ProjectStatus = $"Could not align selection: {ex.Message}";
        }
    }

    private void ToggleConstructionPlacement_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (Viewport.IsConstructionPlacementMode)
        {
            Viewport.SetConstructionPlacementMode(null);
            vm.ProjectStatus = "Construction-plane placement mode stopped.";
            return;
        }
        if (Viewport.SelectionCount == 0)
        {
            vm.ProjectStatus = "Select an object before starting viewport placement.";
            return;
        }
        var selectedObjects = Viewport.SelectedObjectIndices.Select(index => Viewport.SceneObjects[index]).ToArray();
        if (selectedObjects.Any(item => item.IsLocked))
        {
            vm.ProjectStatus = "Unlock the selected objects before starting viewport placement.";
            return;
        }
        if (!TryReadVector(vm.CustomPlaneOriginX, vm.CustomPlaneOriginY, vm.CustomPlaneOriginZ, out var origin) ||
            !TryReadVector(vm.CustomPlaneNormalX, vm.CustomPlaneNormalY, vm.CustomPlaneNormalZ, out var normal))
        {
            vm.ProjectStatus = "Custom plane origin and normal must contain finite numeric coordinates.";
            return;
        }
        try
        {
            var activePlane = Viewport.ActiveWorkPlane?.Geometry;
            Viewport.SetConstructionPlacementMode(activePlane ?? ConstructionPlaneService.Create(origin, normal));
            vm.ProjectStatus = activePlane is null
                ? "Placement mode active: click the viewport to place the selection on the custom plane."
                : $"Placement mode active on work plane '{Viewport.ActiveWorkPlane!.Name}'.";
        }
        catch (Exception ex)
        {
            vm.ProjectStatus = $"Could not activate placement mode: {ex.Message}";
        }
    }

    private void AlignSelectionToCustomPlane_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!TryReadVector(vm.CustomPlaneOriginX, vm.CustomPlaneOriginY, vm.CustomPlaneOriginZ, out var origin) ||
            !TryReadVector(vm.CustomPlaneNormalX, vm.CustomPlaneNormalY, vm.CustomPlaneNormalZ, out var normal))
        {
            vm.ProjectStatus = "Custom plane origin and normal must contain finite numeric coordinates.";
            return;
        }
        if (Viewport.SelectionCount == 0)
        {
            vm.ProjectStatus = "Select one or more objects before aligning to a custom plane.";
            return;
        }
        try
        {
            var plane = ConstructionPlaneService.Create(origin, normal);
            if (!Viewport.AlignSelectionToCustomPlane(plane))
            {
                vm.ProjectStatus = "Custom plane alignment blocked: selection contains a locked object.";
                return;
            }
            vm.ProjectStatus = "Selection origins aligned to the custom construction plane.";
        }
        catch (Exception ex)
        {
            vm.ProjectStatus = $"Could not align to custom plane: {ex.Message}";
        }
    }

    private void PlaceSelectionAtCoordinates_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!TryReadVector(vm.PlacementX, vm.PlacementY, vm.PlacementZ, out var target))
        {
            vm.ProjectStatus = "Placement coordinates must be finite numbers.";
            return;
        }
        if (Viewport.SelectionCount == 0)
        {
            vm.ProjectStatus = "Select one or more objects before coordinate placement.";
            return;
        }
        try
        {
            if (!Viewport.PlaceSelectionOrigin(target))
            {
                vm.ProjectStatus = "Coordinate placement blocked: selection contains a locked object.";
                return;
            }
            vm.ProjectStatus = $"Selection placed at {target.X:0.###}, {target.Y:0.###}, {target.Z:0.###} {UnitSuffix(Viewport.SceneUnit)}.";
        }
        catch (Exception ex)
        {
            vm.ProjectStatus = $"Could not place selection: {ex.Message}";
        }
    }

    private static bool TryReadVector(string x, string y, string z, out Vector3 value)
    {
        value = default;
        if (!float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var px) || !float.IsFinite(px) ||
            !float.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var py) || !float.IsFinite(py) ||
            !float.TryParse(z, NumberStyles.Float, CultureInfo.InvariantCulture, out var pz) || !float.IsFinite(pz))
            return false;
        value = new Vector3(px, py, pz);
        return true;
    }

    private void GridSnap_Changed(object? sender, RoutedEventArgs e)
    {
        if (_refreshingSceneUi || DataContext is not MainWindowViewModel vm) return;
        Viewport.GridSnappingEnabled = vm.GridSnappingEnabled;
        vm.ProjectStatus = Viewport.GridSnappingEnabled
            ? $"Grid snapping enabled at {Viewport.GridSnapIncrement:0.###} {UnitSuffix(Viewport.SceneUnit)}."
            : "Grid snapping disabled.";
    }

    private void GridSnapIncrement_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingSceneUi || DataContext is not MainWindowViewModel vm) return;
        if (!float.TryParse(vm.SelectedGridSnapIncrement, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var increment) ||
            !float.IsFinite(increment) || increment <= 0f)
        {
            vm.ProjectStatus = "Grid increment must be a positive finite number.";
            vm.SelectedGridSnapIncrement = Viewport.GridSnapIncrement.ToString("0.###", CultureInfo.InvariantCulture);
            return;
        }

        Viewport.GridSnapIncrement = increment;
        vm.ProjectStatus = $"Grid snap increment set to {increment:0.###} {UnitSuffix(Viewport.SceneUnit)}.";
    }

    private void MeasurementUnit_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_refreshingSceneUi)
        {
            SyncMeasurementInspector();
            SyncTwoPointMeasurement();
        }
    }

    private void RenameObject_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || Viewport.SelectedObjectIndex < 0)
            return;
        try
        {
            if (Viewport.RenameSelected(vm.SelectedObjectName))
                vm.ProjectStatus = $"Renamed object to '{vm.SelectedObjectName.Trim()}'.";
            else
                vm.ProjectStatus = "Object name is unchanged.";
            RefreshObjectSelector();
        }
        catch (ArgumentException ex)
        {
            vm.ProjectStatus = ex.Message;
        }
    }

    private void SelectGroupMembers_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var groupName = Viewport.SelectedGroupName;
        vm.ProjectStatus = !string.IsNullOrWhiteSpace(groupName) && Viewport.SelectGroupMembers(groupName)
            ? $"Selected all members of '{groupName}'. "
            : "Select a grouped object first.";
        RefreshObjectSelector();
    }

    private void DuplicateGroup_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var groupName = Viewport.SelectedGroupName;
        if (string.IsNullOrWhiteSpace(groupName))
        {
            vm.ProjectStatus = "Select an object in a group first.";
            return;
        }
        try
        {
            vm.ProjectStatus = Viewport.DuplicateSelectedGroup(groupName)
                ? $"Duplicated '{groupName}' as a new group. All copied objects are selected."
                : "The selected group could not be duplicated.";
            RefreshObjectSelector();
        }
        catch (InvalidOperationException ex)
        {
            vm.ProjectStatus = ex.Message;
        }
    }

    private void CreateGroup_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        try
        {
            Viewport.GroupSelection(vm.GroupName);
            vm.ProjectStatus = $"Created group '{vm.GroupName.Trim()}'.";
            RefreshObjectSelector();
        }
        catch (Exception ex) { vm.ProjectStatus = ex.Message; }
    }

    private void RenameGroup_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        try
        {
            vm.ProjectStatus = Viewport.RenameSelectedGroup(vm.GroupName)
                ? $"Renamed group to '{vm.GroupName.Trim()}'."
                : "Select an object that belongs to a group.";
            RefreshObjectSelector();
        }
        catch (Exception ex) { vm.ProjectStatus = ex.Message; }
    }

    private void Ungroup_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.ProjectStatus = Viewport.UngroupSelection() ? "Group removed; objects retained." : "Select a grouped object first.";
        RefreshObjectSelector();
    }

    private void SetParent_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var parent = Viewport.SceneObjects.FirstOrDefault(item =>
            string.Equals(item.Name, vm.SelectedParentObjectName, StringComparison.Ordinal));
        vm.ProjectStatus = parent is not null && Viewport.SetSelectedParent(parent.Id)
            ? $"'{Viewport.SelectedObjectName}' is now parented under '{parent.Name}'. Its world transform was preserved."
            : "Could not set the selected parent. Check selection, locks, and hierarchy cycles.";
        RefreshObjectSelector();
    }

    private void Unparent_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.ProjectStatus = Viewport.SetSelectedParent(null)
            ? "Parent removed. The object's world transform was preserved."
            : "Select one unlocked child object to remove its parent.";
        RefreshObjectSelector();
    }

    private void ToggleHierarchyBranch_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.ProjectStatus = Viewport.ToggleSelectedHierarchyBranch()
            ? "Selected hierarchy branch expanded or collapsed."
            : "Select a parent object that contains child objects.";
        RefreshObjectSelector();
    }

    private void HideGroup_Click(object? sender, RoutedEventArgs e) => SetGroupVisibility(true);
    private void ShowGroup_Click(object? sender, RoutedEventArgs e) => SetGroupVisibility(false);
    private void LockGroup_Click(object? sender, RoutedEventArgs e) => SetGroupLock(true);
    private void UnlockGroup_Click(object? sender, RoutedEventArgs e) => SetGroupLock(false);

    private void SetGroupVisibility(bool hidden)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.ProjectStatus = Viewport.SetSelectedGroupHidden(hidden)
            ? (hidden ? "Group hidden." : "Group shown.")
            : "Select a grouped object first.";
        RefreshObjectSelector();
    }

    private void SetGroupLock(bool locked)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.ProjectStatus = Viewport.SetSelectedGroupLocked(locked)
            ? (locked ? "Group locked." : "Group unlocked.")
            : "Select a grouped object first.";
        RefreshObjectSelector();
    }

    private void ApplyTransform_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || Viewport.SelectedTransform is null) return;
        if (!TryVector(vm.PositionX, vm.PositionY, vm.PositionZ, "Position", out var position, out var error) ||
            !TryVector(vm.RotationX, vm.RotationY, vm.RotationZ, "Rotation", out var rotation, out error) ||
            !TryVector(vm.ScaleX, vm.ScaleY, vm.ScaleZ, "Scale", out var scale, out error))
        {
            vm.ProjectStatus = error;
            return;
        }
        if (scale.X <= 0 || scale.Y <= 0 || scale.Z <= 0 || scale.X > 20 || scale.Y > 20 || scale.Z > 20)
        {
            vm.ProjectStatus = "Scale values must be greater than 0 and no more than 20.";
            return;
        }
        try
        {
            var desired = new SceneTransform { Position = position, RotationDegrees = rotation, Scale = scale };
            bool applied;
            if (Viewport.SelectionCount == 1)
            {
                if (vm.SelectedTransformSpace == "Local")
                    Viewport.SetSelectedTransform(desired);
                else
                {
                    if (vm.SelectedTransformSpace == "Work Plane" && Viewport.ActiveWorkPlane is { } workPlane)
                        desired = desired with { Position = CoordinateFrameService.LocalPointToWorld(position, CoordinateFrameService.FromWorkPlane(workPlane)) };
                    Viewport.SetSelectedWorldTransform(desired);
                }
                applied = true;
            }
            else
            {
                if (vm.SelectedTransformSpace == "Local")
                    desired = desired with { Position = CoordinateSystemService.LocalDirectionToWorld(position, Viewport.SelectedTransform!) };
                else if (vm.SelectedTransformSpace == "Work Plane" && Viewport.ActiveWorkPlane is { } workPlane)
                    desired = desired with { Position = CoordinateFrameService.LocalPointToWorld(position, CoordinateFrameService.FromWorkPlane(workPlane)) };
                applied = Viewport.SetSelectionTransform(desired);
            }
            vm.ProjectStatus = applied
                ? $"Transform applied to {Viewport.SelectionCount} selected object(s), including selected group members."
                : "The selection contains a locked object, or no editable objects are selected.";
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidOperationException)
        {
            vm.ProjectStatus = ex.Message;
        }
    }

    private void ApplyGroupTransform_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || Viewport.SelectedTransform is null) return;
        if (!TryVector(vm.PositionX, vm.PositionY, vm.PositionZ, "Position", out var position, out var error) ||
            !TryVector(vm.RotationX, vm.RotationY, vm.RotationZ, "Rotation", out var rotation, out error) ||
            !TryVector(vm.ScaleX, vm.ScaleY, vm.ScaleZ, "Scale", out var scale, out error))
        {
            vm.ProjectStatus = error;
            return;
        }
        try
        {
            if (vm.SelectedTransformSpace == "Local")
                position = CoordinateSystemService.LocalDirectionToWorld(position, Viewport.SelectedTransform!);
            else if (vm.SelectedTransformSpace == "Work Plane" && Viewport.ActiveWorkPlane is { } workPlane)
                position = CoordinateFrameService.LocalPointToWorld(position, CoordinateFrameService.FromWorkPlane(workPlane));
            var applied = Viewport.ApplySelectedGroupTransform(new SceneTransform
            {
                Position = position,
                RotationDegrees = rotation,
                Scale = scale
            });
            vm.ProjectStatus = applied
                ? "Transform applied to every object in the group."
                : "Select an unlocked group to apply a group transform.";
        }
        catch (ArgumentOutOfRangeException ex) { vm.ProjectStatus = ex.Message; }
    }

    private static bool TryVector(string x, string y, string z, string label, out Vector3 value, out string error)
    {
        error = string.Empty;
        if (float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var vx) && float.IsFinite(vx) &&
            float.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var vy) && float.IsFinite(vy) &&
            float.TryParse(z, NumberStyles.Float, CultureInfo.InvariantCulture, out var vz) && float.IsFinite(vz))
        {
            value = new Vector3(vx, vy, vz);
            return true;
        }
        value = Vector3.Zero;
        error = $"{label} values must be valid finite numbers (use a dot for decimals).";
        return false;
    }

    private async void ImportMesh_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import 3D Mesh",
                AllowMultiple = true,
                FileTypeFilter = [MeshImportFileType]
            });
            var importedItems = new List<SceneObject>();
            foreach (var file in files)
            {
                await using var stream = await file.OpenReadAsync();
                try
                {
                    var imported = await MeshFileService.ImportAsync(stream, file.Name);
                    importedItems.AddRange(imported);
                }
                catch (Exception ex) when (ex is IOException or NotSupportedException)
                {
                    throw new InvalidDataException($"Could not import '{file.Name}': {ex.Message}", ex);
                }
            }
            Viewport.ImportMeshes(importedItems);
            RefreshObjectSelector();
            if (DataContext is MainWindowViewModel vm)
            {
                var warnings = GetMeshQualityWarnings(importedItems);
                vm.ProjectStatus = files.Count == 0 ? vm.ProjectStatus :
                    warnings.Count == 0
                        ? $"Imported {files.Count} mesh file(s) · geometry checks passed"
                        : $"Imported {files.Count} mesh file(s) · {warnings.Count} mesh quality warning(s): {string.Join("; ", warnings.Take(2))}";
            }
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Import failed: {ex.Message}";
        }
    }

    private async void ExportObj_Click(object? sender, RoutedEventArgs e) => await ExportMeshAsync(ObjExportFileType, true);
    private async void ExportStl_Click(object? sender, RoutedEventArgs e) => await ExportMeshAsync(StlExportFileType, false);
    private async void ExportGlb_Click(object? sender, RoutedEventArgs e) => await ExportGlbAsync();
    private async void ExportPly_Click(object? sender, RoutedEventArgs e) => await ExportPlyAsync();
    private async void ExportThreeMf_Click(object? sender, RoutedEventArgs e) => await ExportThreeMfAsync();
    private async void SliceGCode_Click(object? sender, RoutedEventArgs e) => await SliceGCodeAsync();

    private void PreviewSlice_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!vm.TryCreatePrintProfile(out var profile, out var validationError))
        {
            vm.ProjectStatus = $"Invalid print profile: {validationError}";
            return;
        }

        var warnings = GetMeshQualityWarnings(Viewport.SceneObjects);
        if (warnings.Count > 0)
        {
            vm.ProjectStatus = FormatMeshQualityBlock(warnings);
            return;
        }

        try
        {
            var result = Viewport.CreateSlicePreview(profile);
            var preview = new SlicePreviewWindow(result, profile) { WindowStartupLocation = WindowStartupLocation.CenterOwner };
            preview.Show(this);
            vm.ProjectStatus = $"Slice preview ready · {result.Layers.Count} layers · {result.TriangleCount:N0} triangles";
        }
        catch (Exception ex)
        {
            vm.ProjectStatus = $"Preview failed: {ex.Message}";
        }
    }

    private async Task SliceGCodeAsync()
    {
        if (DataContext is not MainWindowViewModel vm)
            return;
        if (!vm.TryCreatePrintProfile(out var profile, out var validationError))
        {
            vm.ProjectStatus = $"Invalid print profile: {validationError}";
            return;
        }

        var warnings = GetMeshQualityWarnings(Viewport.SceneObjects);
        if (warnings.Count > 0)
        {
            vm.ProjectStatus = FormatMeshQualityBlock(warnings);
            return;
        }

        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Slice Scene and Export G-code",
                SuggestedFileName = "JUSU-Print.gcode",
                FileTypeChoices = [GCodeFileType]
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            var result = await Viewport.SliceToGCodeAsync(stream, profile);
            vm.ProjectStatus = $"G-code exported and validated · {result.Layers.Count} layers · {result.FilamentLengthMm / 1000f:F2} m filament · {result.EstimatedTimeSeconds / 60d:F0} min estimate";
        }
        catch (Exception ex)
        {
            vm.ProjectStatus = $"Slicing failed: {ex.Message}";
        }
    }

    private static List<string> GetMeshQualityWarnings(IEnumerable<SceneObject> objects)
    {
        var warnings = new List<string>();
        foreach (var item in objects)
        {
            var report = MeshQualityAnalyzer.Analyze(item.Mesh);
            if (!report.IsValid)
                warnings.Add($"{item.Name}: {report.DegenerateTriangleCount} degenerate triangle(s), {report.NonFiniteVertexCount} non-finite coordinate(s)");
        }
        return warnings;
    }

    private static string FormatMeshQualityBlock(IReadOnlyList<string> warnings)
    {
        var details = string.Join("; ", warnings.Take(3));
        var remaining = warnings.Count > 3 ? $" · and {warnings.Count - 3} more" : "";
        return $"Slicing blocked: fix mesh quality warnings first · {details}{remaining}";
    }

    private async Task ExportGlbAsync()
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export glTF Binary",
                SuggestedFileName = "Scene.glb",
                FileTypeChoices = [GlbExportFileType]
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            await Viewport.ExportGlbAsync(stream);
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Exported: {file.Name}";
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Export failed: {ex.Message}";
        }
    }

    private async Task ExportPlyAsync()
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Stanford PLY",
                SuggestedFileName = "Scene.ply",
                FileTypeChoices = [PlyExportFileType]
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            await Viewport.ExportPlyAsync(stream);
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Exported: {file.Name}";
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Export failed: {ex.Message}";
        }
    }

    private async Task ExportThreeMfAsync()
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export 3MF",
                SuggestedFileName = "Scene.3mf",
                FileTypeChoices = [ThreeMfExportFileType]
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            await MeshFileService.ExportThreeMfAsync(stream, Viewport.SceneObjects);
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Exported 3MF: {file.Name}";
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"3MF export failed: {ex.Message}";
        }
    }

    private async Task ExportMeshAsync(FilePickerFileType fileType, bool obj)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = obj ? "Export Wavefront OBJ" : "Export STL",
                SuggestedFileName = obj ? "Scene.obj" : "Scene.stl",
                FileTypeChoices = [fileType]
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            if (obj) await Viewport.ExportObjAsync(stream);
            else await Viewport.ExportStlAsync(stream);
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Exported: {file.Name}";
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Export failed: {ex.Message}";
        }
    }

    private async void SaveProject_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save JUSU Studio Project",
                SuggestedFileName = "Untitled.jusu",
                FileTypeChoices = [JusuProjectFileType]
            });
            if (file is null) return;
            if (file.Path.IsFile)
            {
                await SceneProjectFileService.SaveAtomicallyAsync(
                    file.Path.LocalPath,
                    (stream, token) => Viewport.SaveProjectAsync(stream, token));
            }
            else
            {
                await using var stream = await file.OpenWriteAsync();
                await Viewport.SaveProjectAsync(stream);
            }
            if (DataContext is MainWindowViewModel vm)
                vm.ProjectStatus = file.Path.IsFile && File.Exists(file.Path.LocalPath + ".bak")
                    ? $"Saved safely: {file.Name} (previous version backed up)"
                    : $"Saved: {file.Name}";
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Save failed: {ex.Message}";
        }
    }

    private async void OpenProject_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open JUSU Studio Project",
                AllowMultiple = false,
                FileTypeFilter = [JusuProjectFileType]
            });
            if (files.Count == 0) return;
            var recoveredFromBackup = false;
            try
            {
                await using var stream = await files[0].OpenReadAsync();
                await Viewport.LoadProjectAsync(stream);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && files[0].Path.IsFile && File.Exists(files[0].Path.LocalPath + ".bak"))
            {
                await using var backup = new FileStream(
                    files[0].Path.LocalPath + ".bak", FileMode.Open, FileAccess.Read, FileShare.Read);
                await Viewport.LoadProjectAsync(backup);
                recoveredFromBackup = true;
            }
            if (DataContext is MainWindowViewModel loadedVm)
                loadedVm.SelectedSceneUnit = Viewport.SceneUnit.ToString();
            RefreshObjectSelector();
            if (DataContext is MainWindowViewModel vm)
                vm.ProjectStatus = recoveredFromBackup
                    ? $"Recovered previous version from backup: {files[0].Name}.bak"
                    : $"Opened: {files[0].Name}";
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"Open failed: {ex.Message}";
        }
    }

    private void Undo_Click(object? sender, RoutedEventArgs e) { Viewport.Undo(); RefreshObjectSelector(); }
    private void Redo_Click(object? sender, RoutedEventArgs e) { Viewport.Redo(); RefreshObjectSelector(); }
    private void Duplicate_Click(object? sender, RoutedEventArgs e)
    {
        var message = Viewport.DuplicateSelected();
        if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = message;
        RefreshObjectSelector();
    }

    private void InspectTopology_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.ProjectStatus = Viewport.InspectSelectedTopology();
    }

    private void ExtrudeFaces_Click(object? sender, RoutedEventArgs e)
    {
        RunCadEdit(() => Viewport.ExtrudeSelectedFaces(ParseIndices(CadFaceIndicesInput.Text),
            ParseFiniteFloat(CadExtrudeDistanceInput.Text, "Extrusion distance")));
    }

    private void InsetFaces_Click(object? sender, RoutedEventArgs e)
    {
        RunCadEdit(() => Viewport.InsetSelectedFaces(ParseIndices(CadFaceIndicesInput.Text),
            ParseFiniteFloat(CadInsetAmountInput.Text, "Inset amount")));
    }

    private void BevelEdges_Click(object? sender, RoutedEventArgs e)
    {
        RunCadEdit(() => Viewport.BevelSelectedEdges(ParseIndices(CadEdgeIndicesInput.Text),
            ParseFiniteFloat(CadBevelWidthInput.Text, "Bevel width")));
    }

    private void BooleanUnion_Click(object? sender, RoutedEventArgs e) =>
        RunCadEdit(() => Viewport.ApplyBooleanToSelection("Union"));

    private void BooleanSubtract_Click(object? sender, RoutedEventArgs e) =>
        RunCadEdit(() => Viewport.ApplyBooleanToSelection("Subtract"));

    private void BooleanIntersect_Click(object? sender, RoutedEventArgs e) =>
        RunCadEdit(() => Viewport.ApplyBooleanToSelection("Intersect"));

    private void ApplyMaterial_Click(object? sender, RoutedEventArgs e)
    {
        RunCadEdit(() =>
        {
            if (DataContext is not MainWindowViewModel vm)
                throw new InvalidOperationException("Material inspector is unavailable.");
            var color = new System.Numerics.Vector3(
                ParseFiniteFloat(vm.MaterialRed, "Material red"),
                ParseFiniteFloat(vm.MaterialGreen, "Material green"),
                ParseFiniteFloat(vm.MaterialBlue, "Material blue"));
            return Viewport.SetSelectedMaterial(color,
                ParseFiniteFloat(vm.MaterialMetallic, "Material metallic"),
                ParseFiniteFloat(vm.MaterialRoughness, "Material roughness"));
        });
    }

    private void SmoothMesh_Click(object? sender, RoutedEventArgs e)
    {
        RunCadEdit(() =>
        {
            if (!int.TryParse(CadSmoothIterationsInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iterations))
                throw new ArgumentException("Smoothing iterations must be a whole number.");
            var strength = ParseFiniteFloat(CadSmoothStrengthInput.Text, "Smoothing strength");
            return Viewport.SmoothSelectedMesh(iterations, strength, CadSmoothPreserveBoundaryCheckBox.IsChecked == true);
        });
    }

    private void MoveVertices_Click(object? sender, RoutedEventArgs e)
    {
        RunCadEdit(() => Viewport.MoveSelectedVertices(ParseIndices(CadVertexIndicesInput.Text),
            new System.Numerics.Vector3(
                ParseFiniteFloat(CadVertexOffsetXInput.Text, "Vertex ΔX"),
                ParseFiniteFloat(CadVertexOffsetYInput.Text, "Vertex ΔY"),
                ParseFiniteFloat(CadVertexOffsetZInput.Text, "Vertex ΔZ"))));
    }

    private void ScaleVertices_Click(object? sender, RoutedEventArgs e)
    {
        RunCadEdit(() => Viewport.ScaleSelectedVertices(ParseIndices(CadVertexIndicesInput.Text),
            ParseFiniteFloat(CadVertexScaleInput.Text, "Vertex scale factor")));
    }

    private void RunCadEdit(Func<string> edit)
    {
        try
        {
            var message = edit();
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = message;
            RefreshObjectSelector();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = $"CAD operation rejected: {ex.Message}";
        }
    }

    private static int[] ParseIndices(string? text)
    {
        var tokens = (text ?? string.Empty).Split([',', ';', ' ', '\t', '\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0 || tokens.Any(token => !int.TryParse(token, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out _)))
            throw new ArgumentException("Enter one or more zero-based indices separated by commas.");
        return tokens.Select(token => int.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture)).ToArray();
    }

    private static float ParseFiniteFloat(string? text, string label)
    {
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value))
            throw new ArgumentException($"{label} must be a finite number.");
        return value;
    }

    private void RunBeamAnalysis_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        try
        {
            var input = new CantileverBeamInput(
                ParseFiniteFloat(vm.BeamLengthMeters, "Beam length"),
                ParseFiniteFloat(vm.BeamWidthMeters, "Beam width"),
                ParseFiniteFloat(vm.BeamHeightMeters, "Beam height"),
                ParseFiniteFloat(vm.BeamYoungsModulusPascals, "Young's modulus"),
                ParseFiniteFloat(vm.BeamTipLoadNewtons, "Tip load"),
                ParseFiniteFloat(vm.BeamYieldStrengthPascals, "Yield strength"),
                ParseFiniteFloat(vm.BeamSafetyFactorTarget, "Target safety factor"));
            var result = CantileverBeamAnalysis.Analyze(input);
            var stressMpa = result.MaximumBendingStressPascals / 1e6;
            var deflectionMm = result.TipDeflectionMeters * 1000;
            var fos = double.IsPositiveInfinity(result.FactorOfSafety)
                ? "∞"
                : result.FactorOfSafety.ToString("0.###", CultureInfo.InvariantCulture);
            var status = result.MeetsTargetSafetyFactor ? "PASS: target safety factor met" : "FAIL: target safety factor not met";
            var deflectionStatus = result.SmallDeflectionAssumptionSatisfied
                ? "small-deflection check: within 10% of span"
                : "WARNING: deflection exceeds 10% of span; linear beam assumptions are unreliable";
            vm.BeamAnalysisResult =
                $"Max bending stress: {stressMpa:0.###} MPa\n" +
                $"Tip deflection: {deflectionMm:0.###} mm\n" +
                $"Max bending moment: {result.MaximumBendingMomentNewtonMeters:0.###} N·m\n" +
                $"Fixed support reaction: {result.FixedSupportReactionNewtons:0.###} N\n" +
                $"Factor of safety: {fos} · {status}\n{deflectionStatus}";
            vm.ProjectStatus = "Cantilever beam analytical case calculated. Verify assumptions before using results.";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            vm.BeamAnalysisResult = $"Analysis rejected: {ex.Message}";
        }
    }

    private void RepairMesh_Click(object? sender, RoutedEventArgs e)
    {
        var message = Viewport.RepairSelectedMeshes();
        if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = message;
        RefreshObjectSelector();
    }

    private void Delete_Click(object? sender, RoutedEventArgs e)
    {
        var message = Viewport.DeleteSelected();
        if (DataContext is MainWindowViewModel vm) vm.ProjectStatus = message;
        RefreshObjectSelector();
    }

    private void AddCube_Click(object? sender, RoutedEventArgs e) { Viewport.AddCube(); RefreshObjectSelector(); }
    private void AddSphere_Click(object? sender, RoutedEventArgs e) { Viewport.AddSphere(); RefreshObjectSelector(); }
    private void AddCylinder_Click(object? sender, RoutedEventArgs e) { Viewport.AddCylinder(); RefreshObjectSelector(); }
    private void AddPlane_Click(object? sender, RoutedEventArgs e) { Viewport.AddPlane(); RefreshObjectSelector(); }

    private void ObjectSelector_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_refreshingSceneUi && ObjectSelector.SelectedIndex >= 0)
            Viewport.SelectObject(ObjectSelector.SelectedIndex);
    }

    private void Hierarchy_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingSceneUi || HierarchyList.SelectedIndex < 0) return;
        var row = HierarchyList.SelectedIndex;
        var indices = Viewport.HierarchyRowObjectIndices;
        if (row >= indices.Count) return;
        if (indices[row] < 0)
        {
            var groupNames = Viewport.HierarchyRowGroupNames;
            if (row < groupNames.Count && groupNames[row] is { } groupName)
                Viewport.ToggleGroupCollapsed(groupName);
            return;
        }
        Viewport.SelectObject(indices[row]);
    }

    private void Transform_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string direction })
            Viewport.MoveSelected(direction == "left" ? new Vector3(-0.1f, 0, 0) : new Vector3(0.1f, 0, 0));
    }

    private void FrameSelected_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.ProjectStatus = Viewport.FrameSelected() ? "Viewport centered on selected object." : "Select an object to frame it.";
    }

    private void FrameSelection_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.ProjectStatus = Viewport.FrameSelection()
                ? $"Viewport fitted to {Viewport.SelectionCount} selected object(s)."
                : "Select one or more objects with geometry to frame them.";
    }

    private void FrameAll_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.ProjectStatus = Viewport.FrameAll() ? "Viewport fitted to the complete scene." : "Add or import geometry before framing the scene.";
    }

    private void ResetView_Click(object? sender, RoutedEventArgs e) => Viewport.ResetView();

    private void TransformSpace_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (sender is ComboBox combo && combo.SelectedItem is string selectedSpace)
            vm.SelectedTransformSpace = selectedSpace;
        if (vm.SelectedTransformSpace == "Work Plane" && Viewport.ActiveWorkPlane is null)
        {
            vm.SelectedTransformSpace = "World";
            vm.ProjectStatus = "Create and activate a work plane before using Work Plane transform space.";
        }
        Viewport.SetTransformSpace(vm.SelectedTransformSpace switch
        {
            "Local" => TransformSpace.Local,
            "Work Plane" => TransformSpace.WorkPlane,
            _ => TransformSpace.World
        });
        SyncTransformInspector();
    }

    private void GizmoMode_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string mode }) Viewport.SetGizmoMode(mode);
    }

    private void Rotate_Click(object? sender, RoutedEventArgs e) => Viewport.RotateSelected(new Vector3(0, 15, 0));
    private void ScaleUp_Click(object? sender, RoutedEventArgs e) => Viewport.ScaleSelected(1.1f);
    private void ScaleDown_Click(object? sender, RoutedEventArgs e) => Viewport.ScaleSelected(0.9f);

    private void Workspace_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string workspace } && DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ActiveWorkspace = workspace;
            ApplyWorkspace(workspace);
        }
    }

    private void ApplyWorkspace(string workspace)
    {
        foreach (var control in ToolbarActions.Children)
            if (control is Control item)
                item.IsVisible = string.Equals(item.Tag?.ToString(), workspace, StringComparison.Ordinal);

        WorkspaceDescription.Text = workspace switch
        {
            "Build" => "Project setup, file exchange and scene preparation.",
            "Scene" => "Model, transform, inspect and organize your geometry.",
            "Print" => "Configure slicing, preview toolpaths and export G-code.",
            _ => "Choose a workspace to focus the available tools."
        };

        BuildWorkspaceButton.Opacity = workspace == "Build" ? 1.0 : 0.68;
        SceneWorkspaceButton.Opacity = workspace == "Scene" ? 1.0 : 0.68;
        PrintWorkspaceButton.Opacity = workspace == "Print" ? 1.0 : 0.68;
    }
}
