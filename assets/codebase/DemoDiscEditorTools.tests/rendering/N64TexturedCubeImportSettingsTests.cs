using System.Reflection;
using DemoDisc.EditorTools;
using helengine;
using helengine.editor;

namespace DemoDisc.EditorTools.tests {
    /// <summary>Persists the procedural grid's N64 texture intent through the real public transaction.</summary>
    public sealed class N64TexturedCubeImportSettingsTests {
        [Fact]
        public void All_sixteen_generated_texture_sidecars_persist_N64_CI4_without_changing_PS2() {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT") ?? throw new InvalidOperationException("Set test root");
            string fixture = Path.Combine(temporary, "demodisc-n64-grid-import-fixture");
            using RenderingTestGeneratedAssetGraph graph = new(fixture);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixture);
            Type type = typeof(TexturedCubeGridSceneFactory);
            string[] paths = (string[])type.GetField("CubeTextureRelativePaths", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            MethodInfo bitmap = type.GetMethod("BuildTextureFileBytes", BindingFlags.Static | BindingFlags.NonPublic)!;
            MethodInfo settings = type.GetMethod("CreateTextureImportSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Assert.Equal(16, paths.Length);
            HashSet<string> processedIds = new();
            using (EditorAuthoringTransaction transaction = session.BeginTransaction()) {
                TexturedCubeGridSceneFactory factory = new(session, transaction);
                for (int i = 0; i < paths.Length; i++) {
                    byte[] bytes = (byte[])bitmap.Invoke(null, new object[] { i })!;
                    var intent = (TextureAssetImportSettings)settings.Invoke(factory, new object[] { i, bytes })!;
                    string id = GeneratedFileTransactionWriter.WriteTexture(session, transaction, paths[i], bytes, intent);
                    Assert.False(string.IsNullOrWhiteSpace(id));
                    Assert.True(processedIds.Add(id));
                }
                transaction.Commit();
            }
            for (int i = 0; i < paths.Length; i++) {
                string source = Path.Combine(fixture, "assets", paths[i].Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(source));
                Assert.True(File.Exists(source + ".hasset"));
                using FileStream file = File.OpenRead(source + ".hasset");
                TextureAssetImportSettings persisted = TextureAssetImportSettingsBinarySerializer.Deserialize(file);
                Assert.True(persisted.Processor.Platforms.ContainsKey("n64"), "The generator must persist an explicit N64 override for " + paths[i]);
                TextureAssetProcessorSettings n64 = persisted.Processor.Platforms["n64"];
                Assert.Equal(64, n64.MaxResolution);
                Assert.Equal(TextureAssetColorFormat.Indexed4, n64.ColorFormat);
                Assert.Equal(TextureAssetAlphaPrecision.A8, n64.AlphaPrecision);
                Assert.Equal(TextureAssetIndexingMethod.QuantizedIndexed.ToString(), n64.IndexingMethodId);
                Assert.Equal(TextureAssetColorFormat.Indexed8, persisted.Processor.Platforms["ps2"].ColorFormat);
                Assert.Equal(TextureAssetAlphaPrecision.A8, persisted.Processor.Platforms["ps2"].AlphaPrecision);
                Assert.Equal("gdi", persisted.Importer.ImporterId);
            }
            Assert.Equal(16, processedIds.Count);
        }
    }
}
