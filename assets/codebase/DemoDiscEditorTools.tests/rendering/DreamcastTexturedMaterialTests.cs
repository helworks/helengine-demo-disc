using System.Reflection;
using ProjectMaterialDefinition = DemoDisc.EditorTools.GeneratedMaterialAssetDefinition;
using ProjectMaterialWriter = DemoDisc.EditorTools.GeneratedMaterialAssetWriteService;
using DemoDisc.EditorTools;
using helengine;
using helengine.editor;
namespace DemoDisc.EditorTools.tests {
    /// <summary>Checks genuine Dreamcast albedo IDs through the production generator and public transaction API.</summary>
    public sealed class DreamcastTexturedMaterialTests {
        static string FixtureRoot() => Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT")
            ?? throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT"), "material-fixture");

        static ProjectMaterialDefinition GridDefinition(TexturedCubeGridSceneFactory factory, int index) =>
            (ProjectMaterialDefinition)typeof(TexturedCubeGridSceneFactory).GetMethod("CreateGeneratedMaterialDefinition",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(factory, new object[] {index})!;

        static ProjectMaterialDefinition ShowcaseDefinition(PbrTexturedShowcaseMaterialFactory factory, string id, string diffuse) =>
            (ProjectMaterialDefinition)typeof(PbrTexturedShowcaseMaterialFactory).GetMethod("CreateDefinition",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(factory, new object[] {id, diffuse, "00000000-0000-0000-0000-000000000003", "1.0"})!;

        static void Check(ProjectMaterialDefinition definition, string texture) {
            Assert.True(definition.Platforms.ContainsKey("dc"), "DC must retain the authored diffuse texture in a platform override.");
            var dc = definition.Platforms["dc"];
            Assert.Equal("dc-standard-v1", dc.SchemaId);
            Assert.Equal(texture, dc.FieldValues["texture-id"]);
            Assert.Equal("#FFFFFFFF", dc.FieldValues["base-color"]);
        }

        [Fact]
        public void SixteenGridDefinitionsRetainDistinctDcAlbedos() {
            string root = FixtureRoot();
            using RenderingTestGeneratedAssetGraph graph = new(root);
            var session = graph.CreateAuthoringSession(root);
            using var transaction = session.BeginTransaction();
            var factory = new TexturedCubeGridSceneFactory(session, transaction);
            HashSet<string> textures = new();
            for (int index = 0; index < 16; ++index) {
                var definition = GridDefinition(factory, index);
                string texture = definition.MaterialAsset.DiffuseTextureAssetId;
                Check(definition, texture);
                Assert.True(textures.Add(texture));
                Assert.Equal(texture, definition.Platforms["xbox"].FieldValues["texture-id"]);
                Assert.Equal(texture, definition.Platforms["ps2"].FieldValues["texture-id"]);
            }
        }

        [Fact]
        public void ShowcaseDefinitionsRetainBothDcAlbedos() {
            string root = FixtureRoot();
            using RenderingTestGeneratedAssetGraph graph = new(root);
            var session = graph.CreateAuthoringSession(root);
            using var transaction = session.BeginTransaction();
            var factory = new PbrTexturedShowcaseMaterialFactory(session, transaction);
            Check(ShowcaseDefinition(factory, PbrTexturedShowcaseMaterialFactory.MetalMaterialAssetId, "00000000-0000-0000-0000-000000000001"), "00000000-0000-0000-0000-000000000001");
            Check(ShowcaseDefinition(factory, PbrTexturedShowcaseMaterialFactory.WoodMaterialAssetId, "00000000-0000-0000-0000-000000000002"), "00000000-0000-0000-0000-000000000002");
        }

        [Fact]
        public void PublicTransactionsPersistAllEighteenDcAlbedos() {
            string root = FixtureRoot();
            using RenderingTestGeneratedAssetGraph graph = new(root);
            var session = graph.CreateAuthoringSession(root);
            var expected = new Dictionary<string,string>();
            using (var transaction = session.BeginTransaction()) {
                var grid = new TexturedCubeGridSceneFactory(session, transaction);
                var writer = new ProjectMaterialWriter(session, transaction);
                for (int index = 0; index < 16; ++index) {
                    string path = "materials/rendering/textured_cube_grid/Cube" + index.ToString("00") + ".hasset";
                    var definition = GridDefinition(grid, index);
                    writer.WriteMaterial(path, definition);
                    expected.Add(path, definition.MaterialAsset.DiffuseTextureAssetId);
                }
                var showcase = new PbrTexturedShowcaseMaterialFactory(session, transaction);
                var metal = ShowcaseDefinition(showcase, PbrTexturedShowcaseMaterialFactory.MetalMaterialAssetId, "00000000-0000-0000-0000-000000000001");
                var wood = ShowcaseDefinition(showcase, PbrTexturedShowcaseMaterialFactory.WoodMaterialAssetId, "00000000-0000-0000-0000-000000000002");
                writer.WriteMaterial(PbrTexturedShowcaseMaterialFactory.MetalMaterialRelativePath, metal);
                writer.WriteMaterial(PbrTexturedShowcaseMaterialFactory.WoodMaterialRelativePath, wood);
                expected.Add(PbrTexturedShowcaseMaterialFactory.MetalMaterialRelativePath, metal.MaterialAsset.DiffuseTextureAssetId);
                expected.Add(PbrTexturedShowcaseMaterialFactory.WoodMaterialRelativePath, wood.MaterialAsset.DiffuseTextureAssetId);
                transaction.Commit();
            }
            using var read = session.BeginTransaction();
            foreach (var pair in expected) {
                ShaderMaterialAsset asset = session.LoadMaterialAsset(pair.Key, "dc", read);
                Assert.Equal(pair.Value, asset.DiffuseTextureAssetId);
            }
        }
    }
}
