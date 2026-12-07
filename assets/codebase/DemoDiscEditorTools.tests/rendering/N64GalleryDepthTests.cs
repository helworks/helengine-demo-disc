using System.Reflection;
using DemoDisc.EditorTools;
using helengine;
using helengine.editor;

namespace DemoDisc.EditorTools.tests {
    public sealed class N64GalleryDepthTests {
        static double Scalar(object value) {
            MethodInfo convert = value.GetType().GetMethod("ToDouble", Type.EmptyTypes);
            return convert == null ? Convert.ToDouble(value) : Convert.ToDouble(convert.Invoke(value, null));
        }

        [Fact]
        public void GalleryPersistsNearOneOnlyForN64AndRetainsCommonProjection() {
            string root = Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT")
                ?? Path.Combine(Path.GetTempPath(), "demodisc-n64-depth", Guid.NewGuid().ToString("N")), "gallery-depth");
            using var graph = new RenderingTestGeneratedAssetGraph(root);
            var session = graph.CreateAuthoringSession(root);
            using var transaction = session.BeginTransaction();
            var factory = new PbrMaterialGallerySceneFactory(session, transaction);
            Entity entity = (Entity)typeof(PbrMaterialGallerySceneFactory)
                .GetMethod("CreateCameraEntity", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(factory, null);
            CameraComponent camera = Assert.Single(entity.Components.OfType<CameraComponent>());
            Assert.Equal(0.1, Scalar(camera.NearPlaneDistance), 6);
            Assert.Equal(96, Scalar(camera.FarPlaneDistance));
            Assert.Equal(new float3(0f, 10f, 16f), entity.LocalPosition);
            EntitySaveComponent save = Assert.Single(entity.Components.OfType<EntitySaveComponent>());
            var persisted = Assert.Single(save.GetOrCreateComponentState(camera).EnumeratePlatformOverrides());
            Assert.True(persisted.Scope.TryGetStepId(SceneOverrideScopeStepKind.Platform, out string platform));
            Assert.Equal("n64", platform);
            Assert.Equal(new[] { nameof(CameraComponent.NearPlaneDistance) }, persisted.EnumeratePropertyOverrides());
            var fields = new EditorTaggedSceneComponentFieldReader(persisted.Payload);
            Assert.True(fields.TryGetFieldReader(nameof(CameraComponent.NearPlaneDistance), out EngineBinaryReader near));
            using (near) Assert.Equal(1, Scalar(near.ReadReal()));
        }
    }
}
