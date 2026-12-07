using System.Reflection;
using DemoDisc.EditorTools;
using helengine;
using helengine.editor;

namespace DemoDisc.EditorTools.tests {
    /// <summary>Requires real authored Xbox diffuse bindings instead of legacy texture-clearing overrides.</summary>
    public sealed class XboxTexturedCubeMaterialTests {
        const string ShaderId = "shaders.rendering.XboxTexturedCubeGrid";

        /// <summary>All sixteen generated materials retain distinct texture identities and the supported shader selection.</summary>
        [Fact]
        public void Xbox_material_definitions_keep_sixteen_real_texture_bindings() {
            string fixture = FixtureRoot();
            using RenderingTestGeneratedAssetGraph graph = new(fixture);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixture);
            using EditorAuthoringTransaction transaction = session.BeginTransaction();
            TexturedCubeGridSceneFactory factory = new(session, transaction);
            MethodInfo create = typeof(TexturedCubeGridSceneFactory).GetMethod("CreateGeneratedMaterialDefinition", BindingFlags.Instance | BindingFlags.NonPublic)!;
            HashSet<string> textures = new();
            for (int i = 0; i < 16; ++i) {
                var definition = (DemoDisc.EditorTools.GeneratedMaterialAssetDefinition)create.Invoke(factory, new object[] { i })!;
                Assert.True(definition.Platforms.ContainsKey("xbox"), "The generator must own the Xbox override rather than retain a stale empty texture sidecar.");
                var xbox = definition.Platforms["xbox"];
                Assert.Equal("standard-shader", xbox.SchemaId);
                Assert.Equal("true", xbox.FieldValues["use-custom-shader"]);
                Assert.Equal(ShaderId, xbox.FieldValues["shader-asset-id"]);
                Assert.Equal(ShaderId + ".vs", xbox.FieldValues["vertex-program"]);
                Assert.Equal(ShaderId + ".ps", xbox.FieldValues["pixel-program"]);
                Assert.Equal("default", xbox.FieldValues["variant"]);
                Assert.Equal(definition.MaterialAsset.DiffuseTextureAssetId, xbox.FieldValues["texture-id"]);
                Assert.True(textures.Add(xbox.FieldValues["texture-id"]));
                Assert.Equal("lit", definition.Platforms["gamecube"].FieldValues["lighting-mode"]);
                Assert.Equal("lit", definition.Platforms["ds"].FieldValues["lighting-mode"]);
                Assert.Equal(definition.MaterialAsset.DiffuseTextureAssetId, definition.Platforms["ps2"].FieldValues["texture-id"]);
            }
            Assert.Equal(16, textures.Count);
        }

        /// <summary>Published material resolution must preserve the generated source and texture IDs through the public authoring API.</summary>
        [Fact]
        public void Xbox_published_materials_resolve_the_generated_shader_and_texture_ids() {
            string fixture = FixtureRoot();
            using RenderingTestGeneratedAssetGraph graph = new(fixture);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixture);
            using (EditorAuthoringTransaction transaction = session.BeginTransaction()) {
                TexturedCubeGridSceneFactory factory = new(session, transaction);
                MethodInfo shader = typeof(TexturedCubeGridSceneFactory).GetMethod("WriteXboxShaderSource", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(shader);
                shader!.Invoke(factory, new object[] { fixture });
                MethodInfo write = typeof(TexturedCubeGridSceneFactory).GetMethod("WriteMaterialAsset", BindingFlags.Instance | BindingFlags.NonPublic)!;
                for (int i = 0; i < 16; ++i) write.Invoke(factory, new object[] { fixture, i });
                transaction.Commit();
            }
            string source = Path.Combine(fixture, "assets", "shaders", "rendering", "XboxTexturedCubeGrid.hlsl");
            Assert.True(File.Exists(source));
            Assert.Equal(ShaderId, ShaderAssetIdUtils.BuildShaderAssetId(source, Path.Combine(fixture, "assets")));
            HashSet<string> textures = new();
            using EditorAuthoringTransaction read = session.BeginTransaction();
            for (int i = 0; i < 16; ++i) {
                ShaderMaterialAsset material = session.LoadMaterialAsset("materials/rendering/textured_cube_grid/Cube" + i.ToString("00") + ".hasset", "xbox", read);
                Assert.Equal(ShaderId, material.ShaderAssetId);
                Assert.Equal("default", material.Variant);
                Assert.False(string.IsNullOrWhiteSpace(material.DiffuseTextureAssetId));
                Assert.True(textures.Add(material.DiffuseTextureAssetId));
            }
        }

        /// <summary>Uses a fixed, externally configured fixture directory without writing the source project.</summary>
        private static string FixtureRoot() {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT");
            if (string.IsNullOrWhiteSpace(temporary)) throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT.");
            return Path.Combine(temporary, "demodisc-xbox-texture-fixture");
        }
    }
}
