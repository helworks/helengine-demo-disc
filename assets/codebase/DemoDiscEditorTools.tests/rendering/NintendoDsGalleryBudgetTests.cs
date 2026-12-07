using System.Reflection;
using DemoDisc.EditorTools;
using helengine;
using helengine.editor;

namespace DemoDisc.EditorTools.tests {
    /// <summary>Checks the Gallery's DS-only authored render mesh against the real frame geometry budget.</summary>
    public sealed class NintendoDsGalleryBudgetTests {
        /// <summary>Retains all twenty-five objects while generating a scoped render variant with room for the floor and UI.</summary>
        [Fact]
        public void GalleryAuthorsOnlyDsReductionAndFitsAllTwentyFiveSpheres() {
            string root = Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT")
                ?? Path.Combine(Path.GetTempPath(), "demodisc-ds-gallery-budget", Guid.NewGuid().ToString("N")), "gallery-budget");
            using var graph = new RenderingTestGeneratedAssetGraph(root);
            var session = graph.CreateAuthoringSession(root);
            using var transaction = session.BeginTransaction();
            var factory = new PbrMaterialGallerySceneFactory(session, transaction);
            RuntimeModel model = graph.ModelCache.GetRuntimeModel(EngineGeneratedModelCache.SphereAssetId);
            RuntimeMaterial material = graph.MaterialCache.GetRuntimeMaterial(EngineGeneratedMaterialCache.StandardAssetId);
            RuntimeMaterial[] materials = Enumerable.Repeat(material, 25).ToArray();
            Entity[] spheres = (Entity[])typeof(PbrMaterialGallerySceneFactory)
                .GetMethod("CreateSphereEntities", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(factory, new object[] { model, materials });
            Assert.Equal(25, spheres.Length);
            ModelAsset source = ModelUtils.GenerateSphereMesh(float3.Zero, float3.One);
            byte[] original = helengine.editor.AssetSerializer.SerializeToBytes(source);
            var stacks = new MeshComponentModifierStackService();
            int triangles = 2;
            int submittedVertices = 6;
            for (int index = 0; index < spheres.Length; index++) {
                Entity entity = spheres[index];
                Assert.Equal(new float3((index % 5 - 2) * 2.4f, 0.8f, (index / 5 - 2) * 2.4f), entity.LocalPosition);
                Assert.Equal(new float3(1.6f), entity.LocalScale);
                MeshComponent mesh = Assert.Single(entity.Components.OfType<MeshComponent>());
                Assert.Same(model, mesh.Model);
                Assert.Same(material, Assert.Single(mesh.Materials));
                EntitySaveComponent save = Assert.Single(entity.Components.OfType<EntitySaveComponent>());
                EntityComponentSaveState state = save.GetOrCreateComponentState(mesh);
                var authored = Assert.Single(state.EnumeratePlatformOverrides());
                Assert.True(authored.Scope.TryGetStepId(SceneOverrideScopeStepKind.Platform, out string platform));
                Assert.Equal("ds", platform);
                EntityComponentSaveState selected = new EntityComponentSaveState();
                selected.SetPlatformOverride("ds", authored);
                MeshComponentModifier modifier = Assert.Single(stacks.TryGetAuthoredStack(selected, "ds"));
                Assert.Equal(MeshComponentModifier.ReduceKind, modifier.Kind);
                Assert.True(modifier.ReductionEnabled);
                foreach (string other in new[] { "common", "n64", "gamecube", "wii", "3ds", "windows", "ps3", "psvita" }) {
                    Assert.Null(stacks.TryGetAuthoredStack(state, other));
                }
                ModelAsset render = ModelGpuSphereProcessor.Create(new ModelGpuReductionProfile {
                    Reduction = new ModelGpuReductionSettings { Enabled = true, MaximumVertices = modifier.MaximumVertices, MaximumIndices = modifier.MaximumIndices },
                    SphereRings = modifier.SphereRings, SphereSectors = modifier.SphereSectors
                });
                Assert.Equal(45, render.Positions.Length);
                Assert.Equal(144, render.Indices16.Length);
                triangles += render.Indices16.Length / 3;
                submittedVertices += render.Indices16.Length;
            }
            Assert.Equal(1202, triangles);
            Assert.True(triangles <= 1536, "Leave at least512 polygon slots for UI and other frame geometry.");
            Assert.True(submittedVertices <= 4608, "Leave at least1536 hardware vertex slots.");
            Assert.Equal(original, helengine.editor.AssetSerializer.SerializeToBytes(source));
            Assert.Equal(325, source.Positions.Length);
            Assert.Equal(1728, source.Indices16.Length);
        }
    }
}
