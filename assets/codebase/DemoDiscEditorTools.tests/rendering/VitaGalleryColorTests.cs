using System.Globalization;
using DemoDisc.EditorTools;
using helengine.editor;

namespace DemoDisc.EditorTools.tests;

public sealed class VitaGalleryColorTests {
    [Fact]
    public void PublicAuthoringPersistsTheGalleryGrayForVitaAndKeepsAllReferenceMaterialPairs() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT")!, "gallery-gray");
        using var graph = new RenderingTestGeneratedAssetGraph(root);
        var session = graph.CreateAuthoringSession(root);
        using (var transaction = session.BeginTransaction()) {
            new PbrMaterialGalleryMaterialFactory(session, transaction).WriteMaterialAssets(root);
            transaction.Commit();
        }
        string[] paths = Directory.GetFiles(Path.Combine(root, "assets"), "M?R?.hasset", SearchOption.AllDirectories);
        Assert.Equal(25, paths.Length);
        var reader = new MaterialAssetSettingsService(root);
        var pairs = new HashSet<string>();
        foreach (string path in paths) {
            string name = Path.GetFileNameWithoutExtension(path);
            int metallic = int.Parse(name.Substring(1, 1), CultureInfo.InvariantCulture);
            int roughness = int.Parse(name.Substring(3, 1), CultureInfo.InvariantCulture);
            Assert.True(reader.TryLoadPlatformSettings(path, "psvita", string.Empty, out var vita));
            Assert.True(vita.FieldValues.TryGetValue("base-color", out string color), "Vita must receive the Gallery's authored base color instead of its platform default.");
            Assert.Equal("#B0B0B0FF", color);
            Assert.Equal("standard-shader", vita.SchemaId);
            foreach (string platform in new[] { "windows", "webgpu", "psp" }) {
                Assert.True(reader.TryLoadPlatformSettings(path, platform, string.Empty, out var reference));
                Assert.Equal((metallic * .25f).ToString("0.00", CultureInfo.InvariantCulture), reference.FieldValues["metallic"]);
                Assert.Equal((roughness * .25f).ToString("0.00", CultureInfo.InvariantCulture), reference.FieldValues["roughness"]);
                Assert.Equal("0.5", reference.FieldValues["specular"]);
                Assert.Equal("#B0B0B0FF", reference.FieldValues["base-color"]);
            }
            pairs.Add(name);
        }
        Assert.Equal(25, pairs.Count);
    }
}
