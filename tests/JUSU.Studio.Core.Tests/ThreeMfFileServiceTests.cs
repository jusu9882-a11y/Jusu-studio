using System.IO.Compression;
using System.Numerics;
using System.Text;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class ThreeMfFileServiceTests
{
    [Fact]
    public async Task ExportAndImport_RoundTripsMultipleWorldTransformedObjects()
    {
        var first = Triangle("Bracket");
        first.Transform = new SceneTransform { Position = new Vector3(5, 2, 0) };
        var second = Triangle("Plate");
        second.Transform = new SceneTransform { Position = new Vector3(-3, 0, 4) };
        await using var output = new MemoryStream();

        await MeshFileService.ExportThreeMfAsync(output, [first, second]);
        output.Position = 0;
        var imported = await MeshFileService.ImportAsync(output, "assembly.3mf");

        Assert.Equal(2, imported.Count);
        Assert.Equal("Bracket", imported[0].Name);
        Assert.Equal("Plate", imported[1].Name);
        Assert.Equal(new Vector3(5, 2, 0), imported[0].Mesh.Vertices[0]);
        Assert.Equal(new Vector3(6, 2, 0), imported[0].Mesh.Vertices[1]);
        Assert.Equal(new Vector3(-3, 0, 4), imported[1].Mesh.Vertices[0]);
    }

    [Fact]
    public async Task ImportAsync_AppliesBuildItemTransform()
    {
        var bytes = CreateArchive("""
            <?xml version="1.0" encoding="UTF-8"?>
            <model xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02" unit="millimeter">
              <resources>
                <object id="7" type="model" name="Translated">
                  <mesh>
                    <vertices><vertex x="0" y="0" z="0"/><vertex x="1" y="0" z="0"/><vertex x="0" y="1" z="0"/></vertices>
                    <triangles><triangle v1="0" v2="1" v3="2"/></triangles>
                  </mesh>
                </object>
              </resources>
              <build><item objectid="7" transform="1 0 0 0 1 0 0 0 1 10 20 30"/></build>
            </model>
            """);

        var imported = ThreeMfFileService.Import(bytes, "fixture");
        var item = Assert.Single(imported);
        Assert.Equal("Translated", item.Name);
        Assert.Equal(new Vector3(10, 20, 30), item.Mesh.Vertices[0]);
        Assert.Equal(new Vector3(11, 20, 30), item.Mesh.Vertices[1]);
    }

    [Fact]
    public void Import_ConvertsDeclaredUnitsToMillimeters()
    {
        var bytes = CreateArchive("""
            <model xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02" unit="inch">
              <resources><object id="1" type="model" name="InchTriangle">
                <mesh>
                  <vertices><vertex x="0" y="0" z="0"/><vertex x="1" y="0" z="0"/><vertex x="0" y="1" z="0"/></vertices>
                  <triangles><triangle v1="0" v2="1" v3="2"/></triangles>
                </mesh>
              </object></resources>
              <build><item objectid="1"/></build>
            </model>
            """);

        var item = Assert.Single(ThreeMfFileService.Import(bytes, "inch"));
        Assert.Equal(new Vector3(25.4f, 0, 0), item.Mesh.Vertices[1]);
        Assert.Equal(new Vector3(0, 25.4f, 0), item.Mesh.Vertices[2]);
    }

    [Fact]
    public void Import_RejectsOutOfRangeTriangleIndex()
    {
        var bytes = CreateArchive("""
            <model xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02" unit="millimeter">
              <resources><object id="1" type="model">
                <mesh>
                  <vertices><vertex x="0" y="0" z="0"/><vertex x="1" y="0" z="0"/><vertex x="0" y="1" z="0"/></vertices>
                  <triangles><triangle v1="0" v2="1" v3="3"/></triangles>
                </mesh>
              </object></resources>
              <build><item objectid="1"/></build>
            </model>
            """);

        Assert.Throws<InvalidDataException>(() => ThreeMfFileService.Import(bytes, "bad"));
    }

    [Fact]
    public void Import_RejectsComponentObjectsInsteadOfSilentlyDroppingThem()
    {
        var bytes = CreateArchive("""
            <model xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02" unit="millimeter">
              <resources><object id="1" type="model"><components/></object></resources>
              <build><item objectid="1"/></build>
            </model>
            """);

        Assert.Throws<NotSupportedException>(() => ThreeMfFileService.Import(bytes, "components"));
    }

    private static byte[] CreateArchive(string model)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("3D/3dmodel.model");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(model);
        }
        return output.ToArray();
    }

    private static SceneObject Triangle(string name) =>
        new(name, new MeshData(name, [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]));
}
