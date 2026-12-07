using helengine;
using helengine.editor;
using DemoDisc.EditorTools;
using System.Reflection;

namespace DemoDisc.EditorTools.tests;

/// <summary>Verifies console-specific visual overrides preserve the serialized Physics scene and its other targets.</summary>
public sealed class PhysicsConsoleOverrideTests {
    /// <summary>Requires a DC-only sphere LOD envelope while leaving the full base scene, bodies and colliders byte-identical.</summary>
    [Fact]
    public void CuratedSphereChildren_UseOnlyDreamcastVisualLod() {
        string root = Environment.GetEnvironmentVariable("HELENGINE_PHYSICS_TEST_ROOT")
            ?? throw new InvalidOperationException("Set the stable Physics authoring test root.");
        using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(root);
        IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(root);
        using EditorAuthoringTransaction transaction = session.BeginTransaction();
        PhysicsSceneFactory factory = new PhysicsSceneFactory(session, transaction);
        BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
        Dictionary<string, SceneAssetReference> references = (Dictionary<string, SceneAssetReference>)typeof(PhysicsSceneFactory)
            .GetField("PhysicsDemoMaterialReferenceCache", flags).GetValue(factory);
        foreach (FieldInfo field in typeof(PhysicsSceneFactory).GetFields(flags)) {
            if (field.FieldType == typeof(string) && field.Name.StartsWith("PhysicsDemo", StringComparison.Ordinal) && field.Name.EndsWith("MaterialRelativePath", StringComparison.Ordinal)) {
                references[(string)field.GetRawConstantValue()] = EngineSceneAssetReferenceFactory.CreateStandardMaterial();
            }
        }
        ComponentPlatformOverridePayloadService codec = new ComponentPlatformOverridePayloadService();
        string[] methods = { "CreateDynamicSphereStackChildren", "CreateDynamicMixedStackChildren" };
        int[] expectedSpheres = { 8, 4 };
        if (Environment.GetEnvironmentVariable("HELENGINE_WRITE_PHYSICS_BASELINE") == "1") {
            string baselineRoot = Environment.GetEnvironmentVariable("HELENGINE_PHYSICS_BASELINE_ROOT")
                ?? throw new InvalidOperationException("Set the stable baseline output root.");
            Directory.CreateDirectory(baselineRoot);
            foreach (string method in methods) {
                SceneEntityAsset[] baselineChildren = (SceneEntityAsset[])typeof(PhysicsSceneFactory).GetMethod(method, flags).Invoke(factory, null);
                SceneAsset baselineScene = new SceneAsset { Id = method, RootEntities = baselineChildren };
                File.WriteAllBytes(Path.Combine(baselineRoot, method + ".hasset"), helengine.files.AssetSerializer.SerializeToBytes(baselineScene, RealRepresentation.Policy));
            }
        }
        for (int index = 0; index < methods.Length; index++) {
            SceneEntityAsset[] children = (SceneEntityAsset[])typeof(PhysicsSceneFactory).GetMethod(methods[index], flags).Invoke(factory, null);
            SceneAsset scene = new SceneAsset { Id = methods[index], RootEntities = children };
            string baselineRoot = Environment.GetEnvironmentVariable("HELENGINE_PHYSICS_BASELINE_ROOT");
            byte[] baseline = null;
            if (!string.IsNullOrWhiteSpace(baselineRoot)) {
                string path = Path.Combine(baselineRoot, methods[index] + ".hasset");
                if (Environment.GetEnvironmentVariable("HELENGINE_WRITE_PHYSICS_BASELINE") != "1") {
                    baseline = File.ReadAllBytes(path);
                }
            }
            int spheres = 0;
            foreach (SceneEntityAsset child in children) {
                if (!child.Components.Any(component => component.ComponentTypeId == "helengine.SphereCollider3DComponent")) {
                    continue;
                }
                spheres++;
                SceneComponentAssetRecord mesh = child.Components.Single(component => component.ComponentTypeId == "helengine.MeshComponent");
                EntityComponentPlatformOverrideState state = Assert.Single(codec.ReadOverrideStates(mesh));
                Assert.Equal(EditorOverrideScope.ForPlatform("dc"), state.Scope);
                EntityComponentSaveState saved = new EntityComponentSaveState();
                EntityComponentPlatformOverrideState copied = saved.GetOrCreateScopedPlatformOverride(state.Scope);
                foreach (KeyValuePair<string, string> pair in state.EnumerateMemberValues()) {
                    copied.SetMemberValue(pair.Key, pair.Value);
                }
                MeshComponentModifierStackService stackService = new MeshComponentModifierStackService();
                MeshComponentModifier modifier = Assert.Single(stackService.ResolveEffectiveStack(saved, "dc"));
                Assert.True(modifier.ReductionEnabled);
                Assert.Equal(64, modifier.MaximumVertices);
                Assert.Equal(384, modifier.MaximumIndices);
                Assert.Equal(6, modifier.SphereRings);
                Assert.Equal(8, modifier.SphereSectors);
                foreach (string other in new[] { "windows", "webgpu", "ps1", "ps2", "psp", "ps3", "psvita", "xbox", "x360", "n64", "gamecube", "wii", "wiiu", "ds", "3ds" }) {
                    Assert.Empty(stackService.ResolveEffectiveStack(saved, other));
                }
                child.Components[Array.IndexOf(child.Components, mesh)] = codec.UnwrapBaseRecord(mesh);
            }
            Assert.Equal(expectedSpheres[index], spheres);
            if (baseline != null) {
                Assert.Equal(baseline, helengine.files.AssetSerializer.SerializeToBytes(scene, RealRepresentation.Policy));
            }
        }
    }

    /// <summary>Requires the single shared Physics tile to select the already-qualified N64 CI4 profile.</summary>
    [Fact]
    public void SphereTile_UsesN64Ci4WithoutOtherPlatformChanges() {
        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        byte[] bytes = (byte[])typeof(PhysicsSceneFactory).GetMethod("BuildPhysicsDemoSphereTileTextureFileBytes", flags).Invoke(null, null);
        TextureAssetImportSettings settings = (TextureAssetImportSettings)typeof(PhysicsSceneFactory)
            .GetMethod("CreateSphereTileTextureImportSettings", flags).Invoke(null, new object[] { bytes });
        Assert.Single(settings.Processor.Platforms);
        TextureAssetProcessorSettings n64 = settings.Processor.Platforms["n64"];
        Assert.Equal(64, n64.MaxResolution);
        Assert.Equal(TextureAssetColorFormat.Indexed4, n64.ColorFormat);
        Assert.Equal(TextureAssetAlphaPrecision.A8, n64.AlphaPrecision);
        Assert.Equal(TextureAssetIndexingMethod.QuantizedIndexed.ToString(), n64.IndexingMethodId);
        Assert.False(string.IsNullOrWhiteSpace(settings.Importer.SourceChecksum));
    }
}
