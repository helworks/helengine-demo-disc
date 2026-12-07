using helengine;
using helengine.editor;
using DemoDisc.EditorTools;

namespace DemoDisc.EditorTools.tests;

/// <summary>Verifies Physics material authoring selects the qualified Xbox color and single-albedo shader profiles.</summary>
public sealed class XboxPhysicsMaterialTests {
    /// <summary>Persists the public Physics authoring output and retains its authored color and albedo on Xbox.</summary>
    [Fact]
    public void PhysicsMaterialPersistence_PreservesColorAndAlbedoWithQualifiedXboxShaders() {
        string root = Environment.GetEnvironmentVariable("HELENGINE_PHYSICS_TEST_ROOT")
            ?? throw new InvalidOperationException("Set HELENGINE_PHYSICS_TEST_ROOT to an isolated stable authoring output root.");
        using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(root);
        IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(root);
        using (EditorAuthoringTransaction transaction = session.BeginTransaction()) {
            PhysicsSceneFactory factory = new PhysicsSceneFactory(session, transaction);
            XboxSimpleLitMaterialAuthoring.WriteShader(session, transaction, root, false);
            XboxSimpleLitMaterialAuthoring.WriteShader(session, transaction, root, true);
            System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(PhysicsSceneFactory).GetMethod("WriteMaterialAsset", flags).Invoke(factory, new object[] {
                root, "Materials/physics/PhysicsDemoBlue.hasset", "PhysicsDemoBlue", new float4(0.33f, 0.56f, 0.90f, 1f), true, true
            });
            typeof(PhysicsSceneFactory).GetMethod("WriteTexturedMaterialAsset", flags).Invoke(factory, new object[] {
                root, "Materials/physics/PhysicsDemoSphereStackBlue.hasset", "PhysicsDemoSphereStackBlue", new float4(0.33f, 0.56f, 0.90f, 1f), true, true
            });
            transaction.Commit();
        }
        using EditorAuthoringTransaction read = session.BeginTransaction();
        string[] paths = { "Materials/physics/PhysicsDemoBlue.hasset", "Materials/physics/PhysicsDemoSphereStackBlue.hasset" };
        for (int index = 0; index < paths.Length; index++) {
            var xbox = session.LoadMaterialPlatformSettings(paths[index], "xbox", read);
            var windows = session.LoadMaterialPlatformSettings(paths[index], "windows", read);
            Assert.Equal("true", xbox.FieldValues["use-custom-shader"]);
            Assert.Equal("shaders.rendering.XboxSimpleLit" + (index == 0 ? "Color" : "Textured"), xbox.FieldValues["shader-asset-id"]);
            Assert.Equal(windows.FieldValues["base-color"], xbox.FieldValues["base-color"]);
            Assert.Equal(index == 0 ? string.Empty : windows.FieldValues["texture-id"], xbox.FieldValues["texture-id"]);
        }
    }
}
