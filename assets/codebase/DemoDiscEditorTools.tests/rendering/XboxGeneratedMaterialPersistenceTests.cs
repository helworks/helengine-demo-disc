using System.Globalization;
using System.Security.Cryptography;
using DemoDisc.EditorTools;
using DemoDisc.testing;
using helengine.editor;

namespace DemoDisc.EditorTools.tests;

public sealed class XboxGeneratedMaterialPersistenceTests {
    static readonly string Root = Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT") ?? Path.GetTempPath(), "xbox-public-generation-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void PublicGenerationPersists27XboxMaterialsShadersAnd25Ps3Pairs() {
        foreach (string path in new[] { PbrTexturedShowcaseMaterialFactory.MetalDiffuseTextureRelativePath, PbrTexturedShowcaseMaterialFactory.MetalRoughnessTextureRelativePath, PbrTexturedShowcaseMaterialFactory.WoodDiffuseTextureRelativePath, PbrTexturedShowcaseMaterialFactory.WoodRoughnessTextureRelativePath }) {
            string source = DemoDiscTestProject.GetPath("assets", path.Replace('/', Path.DirectorySeparatorChar));
            string destination = Path.Combine(Root, "assets", path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, true);
            if (File.Exists(source + ".hasset")) File.Copy(source + ".hasset", destination + ".hasset", true);
        }
        using var graph = new RenderingTestGeneratedAssetGraph(Root);
        var session = graph.CreateAuthoringSession(Root);
        using (var transaction = session.BeginTransaction()) {
            new PbrMaterialGalleryMaterialFactory(session, transaction).WriteMaterialAssets(Root);
            new PbrTexturedShowcaseMaterialFactory(session, transaction).WriteMaterialAssets(Root, session);
            transaction.Commit();
        }
        using var read = session.BeginTransaction();
        try {
        var reader = new MaterialAssetSettingsService(Root);
        for (int m = 0; m < 5; m++) for (int r = 0; r < 5; r++) {
            string relative = $"materials/rendering/pbr_gallery/M{m}R{r}.hasset";
            var material = session.LoadMaterialAsset(relative, "xbox", read);
            Assert.Equal("shaders.rendering.XboxSimpleLitColor", material.ShaderAssetId);
            Assert.Equal("default", material.Variant);
            var color = Assert.Single(material.ConstantBuffers.Where(v => v.Name == "BaseColorBuffer"));
            Assert.Equal(16, color.Data.Length);
            for (int i = 0; i < 4; i++) Assert.InRange(Math.Abs(BitConverter.ToSingle(color.Data, i * 4) - (i == 3 ? 1f : 176f / 255f)), 0, .000001f);
            string path = Path.Combine(Root, "assets", relative);
            Assert.True(reader.TryLoadPlatformSettings(path, "ps3", string.Empty, out var ps3));
            Assert.Equal("ps3-standard-v1", ps3.SchemaId);
            Assert.Equal((m * .25f).ToString("0.00", CultureInfo.InvariantCulture), ps3.FieldValues["metallic"]);
            Assert.Equal((r * .25f).ToString("0.00", CultureInfo.InvariantCulture), ps3.FieldValues["roughness"]);
            Assert.Equal("#B0B0B0FF", ps3.FieldValues["base-color"]);
            Assert.Equal("true", ps3.FieldValues["casts-shadow"]);
            Assert.Equal("true", ps3.FieldValues["receives-shadow"]);
            Assert.True(reader.TryLoadPlatformSettings(path, "psvita", string.Empty, out var vita));
            Assert.Equal("#B0B0B0FF", vita.FieldValues["base-color"]);
        }
        var albedos = new HashSet<string>();
        foreach (string path in new[] { PbrTexturedShowcaseMaterialFactory.MetalMaterialRelativePath, PbrTexturedShowcaseMaterialFactory.WoodMaterialRelativePath }) {
            var xbox = session.LoadMaterialAsset(path, "xbox", read);
            var reference = session.LoadMaterialAsset(path, "windows", read);
            Assert.Equal("shaders.rendering.XboxSimpleLitTextured", xbox.ShaderAssetId);
            Assert.Equal(reference.DiffuseTextureAssetId, xbox.DiffuseTextureAssetId);
            Assert.False(string.IsNullOrWhiteSpace(xbox.DiffuseTextureAssetId));
            Assert.True(albedos.Add(xbox.DiffuseTextureAssetId));
            Assert.True(string.IsNullOrEmpty(xbox.RoughnessTextureAssetId));
            Assert.True(string.IsNullOrEmpty(xbox.NormalTextureAssetId));
        }
        foreach (var shader in new[] { ("XboxSimpleLitColor.hlsl", "4a9e4ef9787b54dd4c176e4a5545209cec527d9e5f24984199f786dc20f9d432"), ("XboxSimpleLitTextured.hlsl", "9d6ed84ec58570f7e95f5cb15eb9b18519b750ac3806567d901785bb41877753") }) {
            byte[] source = File.ReadAllBytes(Path.Combine(Root, "assets", "shaders", "rendering", shader.Item1));
            Assert.Equal(shader.Item2, Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant());
        }
        } catch (Exception primary) {
            // Keep assertion diagnostics even if the transaction also reports a cleanup failure.
            File.WriteAllText(Path.Combine(Root, "primary-test-failure.txt"), primary.ToString());
            throw;
        } finally {
            // Resolving imported materials may populate transaction-owned metadata in this fixture.
            // Finish that transaction before disposing its authoring graph.
            read.Commit();
        }
    }
}
