using helengine;
using helengine.editor;
using helengine.ui;
using DemoDisc.EditorTools;
using DemoDisc.rendering;

namespace DemoDisc.EditorTools.tests {
    /// <summary>
    /// Composes one explicit public authoring graph for rendering definition
    /// tests that require transaction-bound factory construction.
    /// </summary>
    public sealed class RenderingTestGeneratedAssetGraph : IDisposable {
        readonly EditorCore CoreValue;
        readonly EditorCoreInteractionGraphBinding InteractionBinding;
        readonly List<IEditorProjectAuthoringSession> Sessions = new List<IEditorProjectAuthoringSession>();

        public EditorSessionInteractionServices InteractionServices { get; }
        public GeneratedAssetProviderRegistry Registry { get; }
        public EngineGeneratedModelCache ModelCache { get; }
        public EngineGeneratedMaterialCache MaterialCache { get; }
        public EditorSessionRendererResources RendererResources { get; }
        public EditorBuiltInShaderAssetLibrary ShaderLibrary { get; }

        public RenderingTestGeneratedAssetGraph(string projectRootPath) {
            string root = Path.GetFullPath(projectRootPath ?? throw new ArgumentNullException(nameof(projectRootPath)));
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            CoreValue = new EditorCore(new Project { Name = "rendering-test", Path = root });
            CoreValue.Initialize(new RenderingTestRenderManager3D(), new RenderingTestRenderManager2D(), null, new PlatformInfo("test", "test-version"));
            InteractionServices = new EditorSessionInteractionServices();
            InteractionBinding = new EditorCoreInteractionGraphBinding(CoreValue, InteractionServices);
            RendererResources = new EditorSessionRendererResources(
                CoreValue.RenderManager3D,
                CoreValue.RenderManager2D,
                CoreValue.ObjectManager,
                CoreValue.EntityFactory,
                CoreValue.SceneEntityIdAllocator,
                CoreValue.Input,
                () => CoreValue.FrameDeltaSeconds,
                null,
                InteractionServices);
            Registry = new GeneratedAssetProviderRegistry();
            ShaderLibrary = new EditorBuiltInShaderAssetLibrary(new ShaderBackendRegistry());
            ShaderLibrary.RegisterCompiledAsset(ShaderCompileTarget.DirectX11, "ForwardStandardShader.hlsl", new ShaderAsset { Id = "ForwardStandardShader" });
            ModelCache = new EngineGeneratedModelCache(CoreValue);
            MaterialCache = new EngineGeneratedMaterialCache(CoreValue, ShaderLibrary);
        }

        public IEditorProjectAuthoringSession CreateAuthoringSession(string projectRootPath) {
            string root = Path.GetFullPath(projectRootPath);
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            ContentManager contentManager = new ContentManager(new HostFileSystemContentStreamSource(Path.Combine(root, "assets")));
            try {
                IEditorProjectAuthoringSession session = new EditorProjectAuthoringSession(
                    root,
                    Array.Empty<IAssetImporterRegistration>(),
                    contentManager,
                    Registry,
                    ModelCache,
                    MaterialCache,
                    RendererResources);
                Sessions.Add(session);
                return session;
            } catch {
                contentManager.Dispose();
                throw;
            }
        }

        public void Dispose() {
            List<Exception> failures = new List<Exception>();
            for (int index = Sessions.Count - 1; index >= 0; index--) {
                DisposeOne(Sessions[index], failures);
            }
            DisposeOne(Registry, failures);
            DisposeOne(RendererResources, failures);
            DisposeOne(MaterialCache, failures);
            DisposeOne(ModelCache, failures);
            DisposeOne(ShaderLibrary, failures);
            DisposeOne(InteractionBinding, failures);
            DisposeOne(CoreValue, failures);
            if (failures.Count != 0) {
                throw failures.Count == 1 ? failures[0] : new AggregateException(failures);
            }
        }

        static void DisposeOne(IDisposable disposable, List<Exception> failures) {
            try { disposable?.Dispose(); } catch (Exception exception) { failures.Add(exception); }
        }
    }

    sealed class RenderingTestRenderManager3D : RenderManager3D, IShaderRenderManager3D {
        public ShaderCompileTarget ShaderCompileTarget => ShaderCompileTarget.DirectX11;
        public RuntimeMaterial BuildMaterialFromRaw(ShaderMaterialAsset materialAsset, ShaderAsset shaderAsset) => new ShaderRuntimeMaterial();
        public void InvalidateShaderResources(string shaderAssetId, ShaderAsset shaderAsset) { }
        public override RuntimeModel BuildModelFromRaw(ModelAsset data) {
            if (data == null) throw new ArgumentNullException(nameof(data));
            RenderingTestRuntimeModel model = new RenderingTestRuntimeModel();
            model.SetBounds(data.BoundsMin, data.BoundsMax);
            return model;
        }
    }

    sealed class RenderingTestRuntimeModel : RuntimeModel { }

    sealed class RenderingTestRenderManager2D : RenderManager2D {
        public override RuntimeTexture BuildTextureFromRaw(TextureAsset data) {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return new RenderingTestRuntimeTexture { Width = data.Width, Height = data.Height };
        }

        protected override void UpdateTextureRegionCore(
            RuntimeTexture texture,
            int x,
            int y,
            int width,
            int height,
            [NativeNoEscape] byte[] rgba8,
            int sourceRowPitch) { }

        public override void DrawSprite(ISpriteDrawable2D sprite) { }
        public override void DrawText(ITextDrawable2D text) { }
        public override void DrawRoundedRect(IRoundedRectDrawable2D shape) { }
    }

    sealed class RenderingTestRuntimeTexture : RuntimeTexture { }
}
