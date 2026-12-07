using DemoDisc.EditorTools;
using helengine;
using helengine.editor;

namespace DemoDisc.EditorTools.tests;

public sealed class Ps2ShowcaseTextureBudgetTests {
    static readonly string[] Albedos = [PbrTexturedShowcaseMaterialFactory.MetalDiffuseTextureRelativePath, PbrTexturedShowcaseMaterialFactory.WoodDiffuseTextureRelativePath];
    static readonly string[] Roughness = [PbrTexturedShowcaseMaterialFactory.MetalRoughnessTextureRelativePath, PbrTexturedShowcaseMaterialFactory.WoodRoughnessTextureRelativePath];
    static string ImportPath(string root, string path) => Path.Combine(root, "assets", path.Replace('/', Path.DirectorySeparatorChar)) + ".hasset";
    static TextureAssetImportSettings ReadImport(string root, string path) {
        using var stream = File.OpenRead(ImportPath(root, path));
        return TextureAssetImportSettingsBinarySerializer.Deserialize(stream);
    }
    static string CreateProject(string name, int previousResolution) {
        string root = Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT")!, name);
        string source = Environment.GetEnvironmentVariable("HELENGINE_TEST_PROJECT_ROOT")!;
        foreach (string path in Albedos.Concat(Roughness)) {
            string target = Path.Combine(root, "assets", path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(source, "assets", path.Replace('/', Path.DirectorySeparatorChar)), target, true);
            var settings = new TextureAssetImportSettings();
            settings.Importer.ImporterId = "gdi";
            if (previousResolution >= 0 || Roughness.Contains(path)) {
                settings.Processor.Platforms["ps2"] = new TextureAssetProcessorSettings {
                    MaxResolution = Roughness.Contains(path) ? 1024 : previousResolution,
                    ColorFormat = TextureAssetColorFormat.Rgba32,
                    AlphaPrecision = TextureAssetAlphaPrecision.A8
                };
            }
            settings.Processor.Platforms["dc"] = new TextureAssetProcessorSettings {
                MaxResolution = 512, ColorFormat = TextureAssetColorFormat.Rgba32, AlphaPrecision = TextureAssetAlphaPrecision.A8
            };
            settings.Processor.Platforms["n64"] = new TextureAssetProcessorSettings {
                MaxResolution = 64, ColorFormat = TextureAssetColorFormat.Indexed4,
                AlphaPrecision = TextureAssetAlphaPrecision.A8,
                IndexingMethodId = TextureAssetIndexingMethod.QuantizedIndexed.ToString()
            };
            using var stream = File.Create(ImportPath(root, path));
            TextureAssetImportSettingsBinarySerializer.Serialize(stream, settings);
        }
        return root;
    }
    static void Generate(string root, IEditorProjectAuthoringSession session) {
        using var tx = session.BeginTransaction();
        new PbrTexturedShowcaseMaterialFactory(session, tx).WriteMaterialAssets(root, session);
        tx.Commit();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(512)]
    public void PublicGenerationBoundsBothPs2AlbedosWithoutChangingOtherImportIntent(int oldResolution) {
        string root = CreateProject("budget-" + oldResolution, oldResolution);
        using var graph = new RenderingTestGeneratedAssetGraph(root);
        var session = graph.CreateAuthoringSession(root);
        Generate(root, session);
        foreach (string path in Albedos) {
            var settings = ReadImport(root, path);
            Assert.True(settings.Processor.Platforms.ContainsKey("ps2"), "Both Showcase albedos need a PS2 VRAM budget.");
            var ps2 = settings.Processor.Platforms["ps2"];
            Assert.Equal(256, ps2.MaxResolution);
            Assert.Equal(TextureAssetColorFormat.Indexed8, ps2.ColorFormat);
            Assert.Equal(TextureAssetAlphaPrecision.A8, ps2.AlphaPrecision);
            Assert.Equal(TextureAssetIndexingMethod.QuantizedIndexed.ToString(), ps2.IndexingMethodId);
        }
        foreach (string path in Roughness) {
            var ps2 = ReadImport(root, path).Processor.Platforms["ps2"];
            Assert.Equal(1024, ps2.MaxResolution);
            Assert.Equal(TextureAssetColorFormat.Rgba32, ps2.ColorFormat);
            Assert.Equal(TextureAssetAlphaPrecision.A8, ps2.AlphaPrecision);
        }
        foreach (string path in Albedos.Concat(Roughness)) {
            var settings = ReadImport(root, path);
            Assert.Equal(512, settings.Processor.Platforms["dc"].MaxResolution);
            Assert.Equal(TextureAssetColorFormat.Rgba32, settings.Processor.Platforms["dc"].ColorFormat);
            Assert.Equal(64, settings.Processor.Platforms["n64"].MaxResolution);
            Assert.Equal(TextureAssetColorFormat.Indexed4, settings.Processor.Platforms["n64"].ColorFormat);
        }
    }

    [Fact]
    public void RegenerationKeepsAllFourImportSidecarsStable() {
        string root = CreateProject("stable-regeneration", 0);
        using var graph = new RenderingTestGeneratedAssetGraph(root);
        var session = graph.CreateAuthoringSession(root);
        Generate(root, session);
        var before = Albedos.Concat(Roughness).ToDictionary(path => path, path => File.ReadAllBytes(ImportPath(root, path)));
        Generate(root, session);
        foreach (string path in Albedos.Concat(Roughness)) Assert.Equal(before[path], File.ReadAllBytes(ImportPath(root, path)));
    }
}
