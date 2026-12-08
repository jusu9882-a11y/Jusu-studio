using System.Numerics;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class SceneMaterialTests
{
    [Fact]
    public void DefaultMaterialHasValidSurfaceParameters()
    {
        var material = SceneMaterial.Default;
        Assert.Equal(new Vector3(.28f, .68f, .88f), material.BaseColor);
        Assert.Equal(0f, material.Metallic);
        Assert.Equal(.65f, material.Roughness);
    }

    [Theory]
    [InlineData(-.1f, .5f, .5f)]
    [InlineData(.5f, 1.1f, .5f)]
    [InlineData(.5f, .5f, float.NaN)]
    public void MaterialRejectsInvalidColorChannels(float red, float green, float blue)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SceneMaterial(new Vector3(red, green, blue)));
    }

    [Theory]
    [InlineData(-.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    public void MaterialRejectsInvalidMetallic(float metallic)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SceneMaterial(Vector3.One, metallic, .5f));
    }

    [Theory]
    [InlineData(.01f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    public void MaterialRejectsInvalidRoughness(float roughness)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SceneMaterial(Vector3.One, 0, roughness));
    }
}
