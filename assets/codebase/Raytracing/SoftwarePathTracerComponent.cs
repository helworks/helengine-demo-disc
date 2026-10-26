using System;
using System.Collections.Generic;
using DemoDisc.menu;
using helengine;

namespace DemoDisc.Raytracing {
    /// <summary>
    /// Describes the owned-resource stages of one progressive software trace.
    /// </summary>
    public enum SoftwarePathTraceSessionState {
        Uninitialized,
        CreatingPresentation,
        LoadingModels,
        BuildingBvh,
        AllocatingProgressiveBuffers,
        Tracing,
        Failed,
        Disposed
    }

    /// <summary>
    /// Owns one software trace presentation texture and the compact/progressive resources that feed it.
    /// </summary>
    public sealed class SoftwarePathTraceSession : IDisposable {
        readonly RenderManager2D renderManager2D;
        RuntimeTexture presentationTexture;
        [NativeOwnedMember]
        SoftwareTraceScene scene;
        // Borrowed first mesh BVH, retained only for observation; the scene owns all mesh acceleration.
        SoftwareBvh bvh;
        [NativeOwnedMember]
        SoftwarePathTracer tracer;
#if !HELENGINE_CODEGEN_FATAL_ONLY
        /// <summary>Provides a borrowed observation for managed allocation callbacks; the preparation scope retains ownership until initialization completes.</summary>
        SoftwarePathTracer PreparingTracer;
#endif
        [NativeOwnedMember]
        int[] traversalStack;
        bool presentationReleaseAttempted;
        SoftwarePathTraceSessionState state;
        string failureMessage;
        long initializationPeakOwnedBytes;
        long steadyStateOwnedBytes;

        /// <summary>
        /// Initializes one uninitialized session against the renderer that will create and release its texture.
        /// </summary>
        /// <param name="renderManager2D">Exact renderer instance that owns the presentation texture.</param>
        public SoftwarePathTraceSession(RenderManager2D renderManager2D) {
            if (renderManager2D == null) {
                throw new ArgumentNullException(nameof(renderManager2D));
            }
            this.renderManager2D = renderManager2D;
            state = SoftwarePathTraceSessionState.Uninitialized;
        }

        /// <summary>Gets the current ownership stage.</summary>
        public SoftwarePathTraceSessionState State => state;

        /// <summary>Gets the renderer-owned presentation texture while tracing.</summary>
        public RuntimeTexture PresentationTexture => presentationTexture;

        /// <summary>Gets the compact scene while tracing.</summary>
        public SoftwareTraceScene Scene => scene;

        /// <summary>Gets the BVH while tracing.</summary>
        public SoftwareBvh Bvh => bvh;

        /// <summary>Gets the borrowed published tracer. Managed allocation callbacks additionally observe the tracer while its preparation scope owns it.</summary>
        public SoftwarePathTracer Tracer {
            get {
#if !HELENGINE_CODEGEN_FATAL_ONLY
                return tracer ?? PreparingTracer;
#else
                return tracer;
#endif
            }
        }

        /// <summary>Gets the stable failure message after a failed initialization or upload.</summary>
        public string FailureMessage => failureMessage;

        /// <summary>Gets the peak explicit owned bytes observed during initialization.</summary>
        public long InitializationPeakOwnedBytes => initializationPeakOwnedBytes;

        /// <summary>Gets the explicit owned bytes retained during tracing.</summary>
        public long SteadyStateOwnedBytes => steadyStateOwnedBytes;

        /// <summary>
        /// Performs synchronous staged initialization and rolls back every resource on any failure.
        /// </summary>
        /// <param name="sceneRoots">Authored roots to recursively flatten.</param>
        /// <param name="modelSource">Borrowed synchronous source that produces owned CPU-readable models.</param>
        /// <param name="resolution">Exact output resolution.</param>
        /// <param name="camera">Validated authored camera basis.</param>
        /// <param name="exposure">Positive tone-mapping exposure.</param>
        /// <param name="allocator">Optional progressive allocation seam.</param>
        /// <param name="platformName">Optional runtime platform identity used to select the presentation texture format.</param>
        /// <param name="ps1ImageBufferBudgetBytes">Positive PS1 image-buffer budget; models and BVH are separately accounted and other platforms retain their existing behavior.</param>
        public void Initialize(
            List<Entity> sceneRoots,
            ISoftwareModelAssetSource modelSource,
            SoftwareTraceResolution resolution,
            SoftwareTraceCamera camera,
            float exposure,
            ISoftwareTraceBufferAllocator allocator = null,
            string platformName = null,
            long ps1ImageBufferBudgetBytes = SoftwareTraceImageBudget.DefaultPs1Bytes) {
            if (!TryInitialize(sceneRoots, modelSource, resolution, camera, exposure, allocator, platformName, ps1ImageBufferBudgetBytes)) {
                throw new InvalidOperationException(failureMessage);
            }
        }

        /// <summary>Prepares the session with an explicit status for budget and returned-buffer failures. Managed exceptions retain rollback; fatal-only backend errors remain fatal rather than pretending to recover.</summary>
        /// <param name="sceneRoots">Authored roots borrowed while geometry is flattened.</param>
        /// <param name="modelSource">Source producing owned CPU-readable model assets.</param>
        /// <param name="resolution">Validated exact image dimensions.</param>
        /// <param name="camera">Finite orthonormal camera basis.</param>
        /// <param name="exposure">Positive CPU tone-mapping exposure.</param>
        /// <param name="allocator">Optional progressive owned-buffer seam.</param>
        /// <param name="platformName">Runtime platform identifier.</param>
        /// <param name="ps1ImageBufferBudgetBytes">Explicit positive PS1 image-buffer limit, independent of models and BVH.</param>
        /// <returns>True only after complete preparation; false leaves Failed with all reachable owned resources released.</returns>
        public bool TryInitialize(
            List<Entity> sceneRoots,
            ISoftwareModelAssetSource modelSource,
            SoftwareTraceResolution resolution,
            SoftwareTraceCamera camera,
            float exposure,
            ISoftwareTraceBufferAllocator allocator = null,
            string platformName = null,
            long ps1ImageBufferBudgetBytes = SoftwareTraceImageBudget.DefaultPs1Bytes) {
            if (state != SoftwarePathTraceSessionState.Uninitialized) {
                throw new InvalidOperationException("Software path trace session initialization is permitted only once.");
            }

            long displayBytes = 0L;
#if !HELENGINE_CODEGEN_FATAL_ONLY
            try {
#endif
                if (!SoftwareTraceImageBudget.TryValidate(resolution, platformName, ps1ImageBufferBudgetBytes, out string budgetFailure)) {
                    FailPreparation(budgetFailure);
                    return false;
                }
                ValidateInitializationArguments(sceneRoots, modelSource, resolution, camera, exposure);
                int presentationBytesPerPixel = IsDsPlatform(platformName) ? 2 : 4;
                displayBytes = checked((long)resolution.Width * resolution.Height * presentationBytesPerPixel);
                state = SoftwarePathTraceSessionState.CreatingPresentation;
                CreatePresentationTexture(resolution, platformName);
                ObservePeak(checked(displayBytes + displayBytes));
                if (CancelDisposedInitialization()) return false;

                state = SoftwarePathTraceSessionState.LoadingModels;
                NativeOwnership.DisposeAndRelease(ref scene);
                scene = SoftwareTraceScene.Build(sceneRoots, modelSource);
                ObservePeak(checked(displayBytes + scene.InitializationPeakOwnedBytes));
                if (CancelDisposedInitialization()) return false;

                state = SoftwarePathTraceSessionState.BuildingBvh;
                bvh = null;
                bvh = scene.MeshBvhs[0];
                long bvhBytes = 0; // All shared mesh acceleration is included in the scene payload.
                ObservePeak(checked(displayBytes + scene.SteadyStateOwnedBytes + bvhBytes));
                if (CancelDisposedInitialization()) return false;

                NativeOwnership.Release(ref traversalStack);
                traversalStack = new int[SoftwareBvh.TraversalStackCapacity];
                ObservePeak(checked(displayBytes + scene.SteadyStateOwnedBytes + bvhBytes + ((long)traversalStack.Length * 4L)));
                if (CancelDisposedInitialization()) return false;

                state = SoftwarePathTraceSessionState.AllocatingProgressiveBuffers;
                SoftwarePathTracer initializingTracer = new SoftwarePathTracer(scene, traversalStack);
                try {
#if !HELENGINE_CODEGEN_FATAL_ONLY
                    SetPreparingTracer(initializingTracer);
#endif
                    if (!initializingTracer.TryInitializeProgressive(resolution, camera, exposure, allocator)) {
                        if (!CancelDisposedInitialization()) {
                            FailPreparation("Software progressive buffers could not be allocated.");
                        }
                        return false;
                    }
                    if (CancelDisposedInitialization()) return false;
                    NativeOwnership.DisposeAndRelease(ref tracer);
                    tracer = initializingTracer;
                    initializingTracer = null;
                } finally {
#if !HELENGINE_CODEGEN_FATAL_ONLY
                    PreparingTracer = null;
#endif
                    NativeOwnership.DisposeAndRelease(ref initializingTracer);
                }

                steadyStateOwnedBytes = checked(displayBytes
                    + scene.SteadyStateOwnedBytes
                    + bvhBytes
                    + ((long)traversalStack.Length * 4L)
                    + tracer.ProgressiveOwnedBytes);
                ObservePeak(steadyStateOwnedBytes);
                state = SoftwarePathTraceSessionState.Tracing;
                return true;
#if !HELENGINE_CODEGEN_FATAL_ONLY
            }
            catch {
                if (state == SoftwarePathTraceSessionState.Disposed) {
                    // A synchronous seam may dispose the session before the current stage returns
                    // its newly-created resource. Run one final rollback pass after that resource
                    // becomes reachable, while preserving Disposed and the original exception.
                    CleanupOwnedResources();
                    throw;
                }

                failureMessage = "Software path tracing failed.";
                CleanupOwnedResources();
                state = SoftwarePathTraceSessionState.Failed;
                throw new InvalidOperationException(failureMessage);
            }
#endif
        }

#if !HELENGINE_CODEGEN_FATAL_ONLY
        /// <summary>
        /// Retains a borrowed view of the tracer for synchronous allocation observers while the initialization scope owns it.
        /// The caller clears this view before releasing the tracer or publishing ownership to the session.
        /// </summary>
        /// <param name="preparingTracer">Borrowed tracer whose lifetime remains controlled by the initialization scope.</param>
        void SetPreparingTracer([NativeRetainsBorrow] SoftwarePathTracer preparingTracer) {
            PreparingTracer = preparingTracer;
        }
#endif

        /// <summary>Publishes a known preparation failure only after releasing reachable resources in reverse dependency order.</summary>
        /// <param name="message">Specific validation or allocation-status diagnostic.</param>
        void FailPreparation(string message) {
            CleanupOwnedResources();
            failureMessage = message;
            state = SoftwarePathTraceSessionState.Failed;
        }

        /// <summary>
        /// Renders and uploads exactly one edge-clipped tile from the persistent tile buffer.
        /// </summary>
        /// <returns>The uploaded tile rectangle.</returns>
        public SoftwareTraceTile RenderAndUploadNextTile() {
            if (state != SoftwarePathTraceSessionState.Tracing || tracer == null || presentationTexture == null) {
                throw new InvalidOperationException("Software path tracing is not in the tracing state.");
            }

#if !HELENGINE_CODEGEN_FATAL_ONLY
            try {
#endif
                SoftwareTraceTile tile = tracer.RenderNextTile();
                renderManager2D.UpdateTextureRegion(
                    presentationTexture,
                    tile.X,
                    tile.Y,
                    tile.Width,
                    tile.Height,
                    tracer.TileRgba8,
                    tracer.TileRowPitch);
                return tile;
#if !HELENGINE_CODEGEN_FATAL_ONLY
            }
            catch {
                failureMessage = "Software path tracing failed.";
                CleanupOwnedResources();
                state = SoftwarePathTraceSessionState.Failed;
                throw new InvalidOperationException(failureMessage);
            }
#endif
        }

        /// <summary>
        /// Releases progressive state, BVH arrays, and the presentation texture through its creator exactly once.
        /// </summary>
        public void Dispose() {
            CleanupOwnedResources();
            NativeOwnership.DisposeAndRelease(ref tracer);
            bvh = null;
            NativeOwnership.Release(ref traversalStack);
            NativeOwnership.DisposeAndRelease(ref scene);
            state = SoftwarePathTraceSessionState.Disposed;
        }

        /// <summary>
        /// Validates all non-engine initialization inputs before taking ownership of resources.
        /// </summary>
        static void ValidateInitializationArguments(
            List<Entity> sceneRoots,
            ISoftwareModelAssetSource modelSource,
            SoftwareTraceResolution resolution,
            SoftwareTraceCamera camera,
            float exposure) {
            if (sceneRoots == null) {
                throw new ArgumentNullException(nameof(sceneRoots));
            }
            if (sceneRoots.Count == 0) {
                throw new ArgumentException("At least one scene root is required.", nameof(sceneRoots));
            }
            if (modelSource == null) {
                throw new ArgumentNullException(nameof(modelSource));
            }
            if (resolution.Width > ushort.MaxValue || resolution.Height > ushort.MaxValue) {
                throw new ArgumentOutOfRangeException(nameof(resolution), "Presentation texture dimensions exceed the raw texture limit.");
            }
            if (resolution.Width <= 0 || resolution.Height <= 0) {
                throw new ArgumentOutOfRangeException(nameof(resolution), "Trace dimensions must be positive.");
            }
            _ = new SoftwareTraceCamera(
                camera.Origin,
                camera.Forward,
                camera.Right,
                camera.Up,
                camera.VerticalFieldOfViewDegrees);
            if (!float.IsFinite(exposure) || exposure <= 0f) {
                throw new ArgumentOutOfRangeException(nameof(exposure), "Trace exposure must be finite and positive.");
            }
        }

        /// <summary>
        /// Creates the blank opaque presentation texture and immediately disposes its CPU asset.
        /// </summary>
        void CreatePresentationTexture(SoftwareTraceResolution resolution, string platformName) {
            bool useRgba4444 = IsDsPlatform(platformName);
            int bytesPerPixel = useRgba4444 ? 2 : 4;
            int byteCount = checked(resolution.Width * resolution.Height * bytesPerPixel);
            TextureAsset rawTexture = new TextureAsset {
                Width = (ushort)resolution.Width,
                Height = (ushort)resolution.Height,
                ColorFormat = useRgba4444 ? TextureAssetColorFormat.Rgba4444 : TextureAssetColorFormat.Rgba32,
                AlphaPrecision = useRgba4444 ? TextureAssetAlphaPrecision.A4 : TextureAssetAlphaPrecision.A8,
                Colors = new byte[byteCount]
            };
            if (useRgba4444) {
                for (int pixel = 1; pixel < rawTexture.Colors.Length; pixel += 2) {
                    rawTexture.Colors[pixel] = 0xF0;
                }
            } else {
                for (int pixel = 3; pixel < rawTexture.Colors.Length; pixel += 4) {
                    rawTexture.Colors[pixel] = byte.MaxValue;
                }
            }

            try {
                presentationTexture = renderManager2D.BuildTextureFromRaw(rawTexture);
                if (presentationTexture == null) {
                    throw new InvalidOperationException("The 2D renderer returned no presentation texture.");
                }
                if (presentationTexture.Width != resolution.Width || presentationTexture.Height != resolution.Height) {
                    throw new InvalidOperationException("The 2D renderer returned a presentation texture with unexpected dimensions.");
                }
            }
            finally {
                rawTexture.Dispose();
            }
        }

        /// <summary>Returns whether one platform uses the Nintendo DS native presentation format.</summary>
        static bool IsDsPlatform(string platformName) {
            return string.Equals(platformName, "ds", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Drops every owned field in the required reverse dependency order and suppresses duplicate release attempts.
        /// </summary>
        void CleanupOwnedResources() {
            steadyStateOwnedBytes = 0L;
            NativeOwnership.DisposeAndRelease(ref tracer);
            bvh = null;
            NativeOwnership.Release(ref traversalStack);
            NativeOwnership.DisposeAndRelease(ref scene);

            RuntimeTexture ownedTexture = presentationTexture;
            presentationTexture = null;
            if (ownedTexture != null && !presentationReleaseAttempted) {
                presentationReleaseAttempted = true;
#if !HELENGINE_CODEGEN_FATAL_ONLY
                try {
#endif
                    renderManager2D.ReleaseTexture(ownedTexture);
#if !HELENGINE_CODEGEN_FATAL_ONLY
                }
                catch {
                    // Cleanup is idempotent even when a backend release reports its own failure.
                }
#endif
            }
            initializationPeakOwnedBytes = 0L;
        }

        /// <summary>Records the maximum explicit owned-byte estimate observed so far.</summary>
        void ObservePeak(long value) {
            if (value > initializationPeakOwnedBytes) {
                initializationPeakOwnedBytes = value;
            }
        }

        /// <summary>Reports disposal during synchronous preparation without publishing late callback resources or dereferencing a destroyed session-owned tracer.</summary>
        /// <returns>True after cleaning late resources when disposal interrupted preparation.</returns>
        bool CancelDisposedInitialization() {
            if (state == SoftwarePathTraceSessionState.Disposed) {
                CleanupOwnedResources();
                failureMessage = "The software path trace session has been disposed.";
                return true;
            }
            return false;
        }

        }

    /// <summary>
    /// Drives one authored DemoDisc software path tracing presentation.
    /// </summary>
    public sealed class SoftwarePathTracerComponent : UpdateComponent {
        /// <summary>Authored output sprite entity reference.</summary>
        public SceneEntityReference OutputSpriteEntityReference { get; set; }

        /// <summary>Authored SPP diagnostic text entity reference.</summary>
        public SceneEntityReference SppTextEntityReference { get; set; }

        /// <summary>Authored elapsed diagnostic text entity reference.</summary>
        public SceneEntityReference ElapsedTextEntityReference { get; set; }

        /// <summary>Authored rays-per-second diagnostic text entity reference.</summary>
        public SceneEntityReference RaysPerSecondTextEntityReference { get; set; }

        /// <summary>Authored world-space camera origin.</summary>
        public float3 TraceCameraOrigin { get; set; }

        /// <summary>Authored camera forward basis.</summary>
        public float3 TraceCameraForward { get; set; }

        /// <summary>Authored camera right basis.</summary>
        public float3 TraceCameraRight { get; set; }

        /// <summary>Authored camera up basis.</summary>
        public float3 TraceCameraUp { get; set; }

        /// <summary>Authored vertical camera field of view in degrees.</summary>
        public float VerticalFieldOfViewDegrees { get; set; }

        /// <summary>Authored positive CPU tone-mapping exposure.</summary>
        public float Exposure { get; set; }

        SpriteComponent outputSprite;
        TextComponent sppText;
        TextComponent elapsedText;
        TextComponent raysPerSecondText;
        [NativeOwnedMember]
        SoftwarePathTraceSession session;
        string componentFailureMessage;
        double traceStartSeconds;
        double lastHudRefreshSeconds;
        int lastHudSpp = -1;
        SoftwarePathTraceSessionState lastHudState;
        bool lifecycleInitialized;
        bool returnRequested;
        bool componentDisposed;

        /// <summary>Current session state, or Failed when component initialization failed before a session was created.</summary>
        public SoftwarePathTraceSessionState SessionState => (componentDisposed || returnRequested)
            ? SoftwarePathTraceSessionState.Disposed
            : (componentFailureMessage != null
                ? SoftwarePathTraceSessionState.Failed
                : (session == null ? SoftwarePathTraceSessionState.Uninitialized : session.State));

        /// <summary>Completed progressive samples per pixel.</summary>
        public int CompletedSpp {
            get {
                if (session == null || session.Tracer == null) {
                    return 0;
                }
                return session.Tracer.CompletedPasses;
            }
        }

        /// <summary>Elapsed trace seconds measured from Core.TotalElapsedSeconds.</summary>
        public double ElapsedTraceSeconds {
            get {
                if (session == null || OwnerCore == null || SessionState == SoftwarePathTraceSessionState.Uninitialized) {
                    return 0d;
                }
                return ComputeElapsedTraceSeconds(OwnerCore.TotalElapsedSeconds, traceStartSeconds, SessionState);
            }
        }

        /// <summary>Total primary, bounce, and shadow rays launched.</summary>
        public long TotalRays {
            get {
                if (session == null || session.Tracer == null) {
                    return 0L;
                }
                return session.Tracer.RayCount;
            }
        }

        /// <summary>Total rays divided by finite positive elapsed trace seconds.</summary>
        public double RaysPerSecond => ElapsedTraceSeconds > 0d && double.IsFinite(ElapsedTraceSeconds)
            ? TotalRays / ElapsedTraceSeconds
            : 0d;

        /// <summary>Samples discarded because a non-finite intermediate value was observed.</summary>
        public long NonFiniteSampleCount {
            get {
                if (session == null || session.Tracer == null) {
                    return 0L;
                }
                return session.Tracer.NonFiniteSampleCount;
            }
        }

        /// <summary>Explicit initialization peak bytes, excluding runtime/backend allocator overhead.</summary>
        public long InitializationPeakOwnedBytes {
            get {
                if (session == null) {
                    return 0L;
                }
                return session.InitializationPeakOwnedBytes;
            }
        }

        /// <summary>Explicit steady-state bytes, excluding runtime/backend allocator overhead.</summary>
        public long SteadyStateOwnedBytes {
            get {
                if (session == null) {
                    return 0L;
                }
                return session.SteadyStateOwnedBytes;
            }
        }

        /// <summary>Whether Return has been consumed by this component lifetime.</summary>
        public bool ReturnRequested => returnRequested;

        /// <summary>Initializes deterministic safe camera and exposure defaults.</summary>
        public SoftwarePathTracerComponent() {
            TraceCameraOrigin = new float3(0f, 0f, 3f);
            TraceCameraForward = new float3(0f, 0f, -1f);
            TraceCameraRight = new float3(1f, 0f, 0f);
            TraceCameraUp = new float3(0f, 1f, 0f);
            VerticalFieldOfViewDegrees = 45f;
            Exposure = 1f;
            Ps1ImageBufferBudgetBytes = SoftwareTraceImageBudget.DefaultPs1Bytes;
            lastHudState = SoftwarePathTraceSessionState.Uninitialized;
        }

        /// <summary>Configures the positive PS1-only image-buffer ceiling. This excludes models/BVH; other platforms retain their established image allocation policy.</summary>
        public long Ps1ImageBufferBudgetBytes { get; set; }

        /// <summary>Resets only local lifecycle flags while the authored hierarchy is still being attached.</summary>
        public override void ComponentAdded(Entity entity) {
            base.ComponentAdded(entity);
            lifecycleInitialized = false;
            returnRequested = false;
            componentDisposed = false;
            componentFailureMessage = null;
            NativeOwnership.DisposeAndRelease(ref session);
            outputSprite = null;
            sppText = null;
            elapsedText = null;
            raysPerSecondText = null;
            lastHudSpp = -1;
            lastHudRefreshSeconds = 0d;
        }

        /// <summary>
        /// Resolves authored references and performs one synchronous staged initialization after hierarchy materialization.
        /// </summary>
        public override void ComponentInitialized(Entity entity) {
            if (lifecycleInitialized) {
                return;
            }

            lifecycleInitialized = true;
#if !HELENGINE_CODEGEN_FATAL_ONLY
            try {
#endif
                ValidateComponentSettings();
                outputSprite = FindRequiredComponent<SpriteComponent>(OutputSpriteEntityReference, "output sprite", out _);
                sppText = FindRequiredComponent<TextComponent>(SppTextEntityReference, "SPP text", out _);
                elapsedText = FindRequiredComponent<TextComponent>(ElapsedTextEntityReference, "elapsed text", out _);
                raysPerSecondText = FindRequiredComponent<TextComponent>(RaysPerSecondTextEntityReference, "rays-per-second text", out _);
                NativeOwnership.DisposeAndRelease(ref session);
                session = new SoftwarePathTraceSession(OwnerCore.RenderManager2D);
                SoftwareTraceResolution resolution = SoftwareTraceResolution.ForPlatform(OwnerCore.PlatformInfo.Name);
                SoftwareTraceCamera camera = new SoftwareTraceCamera(
                    TraceCameraOrigin,
                    TraceCameraForward,
                    TraceCameraRight,
                    TraceCameraUp,
                    VerticalFieldOfViewDegrees);
                List<Entity> sceneRoots = new List<Entity>();
                sceneRoots.Add(Parent);
                ContentSoftwareModelAssetSource modelSource = new ContentSoftwareModelAssetSource(OwnerCore.ContentManager);
                bool prepared;
                try {
                    prepared = session.TryInitialize(
                        sceneRoots,
                        modelSource,
                        resolution,
                        camera,
                        Exposure,
                        null,
                        OwnerCore.PlatformInfo.Name,
                        Ps1ImageBufferBudgetBytes);
                } finally {
                    NativeOwnership.Release(ref modelSource);
                }
                if (!prepared) {
                    HandleInitializationFailure();
                    base.ComponentInitialized(entity);
                    return;
                }
                outputSprite.Texture = session.PresentationTexture;
                traceStartSeconds = OwnerCore.TotalElapsedSeconds;
                lastHudRefreshSeconds = 0d;
                lastHudSpp = -1;
                RefreshHud(true);
#if !HELENGINE_CODEGEN_FATAL_ONLY
            }
            catch {
                HandleInitializationFailure();
            }
#endif

            base.ComponentInitialized(entity);
        }

        /// <summary>Detaches presentation borrowers and disposes the failed session before showing its explicit diagnostic in the authored HUD.</summary>
        void HandleInitializationFailure() {
            if (session == null || string.IsNullOrWhiteSpace(session.FailureMessage)) {
                componentFailureMessage = CreateComponentFailureMessage();
            } else {
                componentFailureMessage = session.FailureMessage;
            }
            if (outputSprite != null) {
                outputSprite.Texture = null;
            }
            if (session != null) {
                NativeOwnership.DisposeAndRelease(ref session);
            }
            if (sppText != null) {
                sppText.Text = "Trace error: " + componentFailureMessage;
            }
        }

        /// <summary>Renders at most one tile and upload per update, with platform-specific Return handling.</summary>
        public override void Update() {
            base.Update();
            if (SessionState != SoftwarePathTraceSessionState.Tracing || session == null) {
                RefreshHud(false);
                return;
            }

            if (ShouldPollControllerReturn(OwnerCore.PlatformInfo.Name) && DemoDiscReturnInputUtils.WasReturnPressed(OwnerCore.Input)) {
                RequestReturnToMainMenu();
                return;
            }

#if !HELENGINE_CODEGEN_FATAL_ONLY
            try {
#endif
                session.RenderAndUploadNextTile();
#if !HELENGINE_CODEGEN_FATAL_ONLY
            }
            catch {
                if (session == null || string.IsNullOrWhiteSpace(session.FailureMessage)) {
                    componentFailureMessage = CreateComponentFailureMessage();
                }
                else {
                    componentFailureMessage = session.FailureMessage;
                }
                if (outputSprite != null) {
                    outputSprite.Texture = null;
                }
            }
#endif
            RefreshHud(false);
        }

        /// <summary>Clears UI texture and disposes session without requesting a scene transition.</summary>
        public override void ComponentRemoved(Entity entity) {
            ClearOutputTextureAndDisposeSession();
            base.ComponentRemoved(entity);
        }

        /// <summary>Releases session resources and calls the base component disposer once.</summary>
        public override void Dispose() {
            bool wasDisposed = componentDisposed;
            componentDisposed = true;
            try {
                ClearOutputTextureAndDisposeSession();
            }
            finally {
                NativeOwnership.DisposeAndRelease(ref session);
                if (!wasDisposed) {
                    base.Dispose();
                }
            }
        }

        /// <summary>Formats one visible SPP HUD value.</summary>
        public static string FormatSpp(int completedSpp) {
            return "SPP: " + Math.Max(0, completedSpp);
        }

        /// <summary>Formats one visible elapsed-time HUD value.</summary>
        public static string FormatElapsed(double elapsedSeconds) {
            return "Time: " + FormatFixedNonnegative(elapsedSeconds, 2) + "s";
        }

        /// <summary>Formats one visible rays-per-second HUD value.</summary>
        public static string FormatRaysPerSecond(double raysPerSecond) {
            return "Rays/s: " + FormatFixedNonnegative(raysPerSecond, 1);
        }

        /// <summary>Formats one nonnegative fixed-point value without culture-sensitive composite formatting.</summary>
        static string FormatFixedNonnegative(double value, int decimalPlaces) {
            if (!double.IsFinite(value) || value <= 0d) {
                value = 0d;
            }

            double scale = decimalPlaces == 2 ? 100d : 10d;
            double maximum = int.MaxValue / scale;
            value = Math.Min(value, maximum);
            int scaled = (int)Math.Round(value * scale, MidpointRounding.AwayFromZero);
            int whole = scaled / (int)scale;
            int fractional = Math.Abs(scaled % (int)scale);
            if (decimalPlaces == 2) {
                return whole + "." + (fractional < 10 ? "0" : string.Empty) + fractional;
            }

            return whole + "." + fractional;
        }

        /// <summary>Computes relative trace time without treating an origin timestamp of zero as uninitialized.</summary>
        public static double ComputeElapsedTraceSeconds(double totalElapsedSeconds, double traceStartSeconds, SoftwarePathTraceSessionState state) {
            if (state == SoftwarePathTraceSessionState.Uninitialized || state == SoftwarePathTraceSessionState.Disposed) {
                return 0d;
            }
            if (!double.IsFinite(totalElapsedSeconds) || !double.IsFinite(traceStartSeconds)) {
                return 0d;
            }
            return Math.Max(0d, totalElapsedSeconds - traceStartSeconds);
        }

        /// <summary>Returns whether one HUD refresh is due under the four-refreshes-per-trace-second limit.</summary>
        public static bool ShouldRefreshHud(double elapsedSeconds, int completedSpp, SoftwarePathTraceSessionState state, double lastRefreshSeconds, int lastSpp, SoftwarePathTraceSessionState lastState) {
            return state != lastState || completedSpp != lastSpp || elapsedSeconds - lastRefreshSeconds >= 0.25d;
        }

        /// <summary>Returns whether the desktop controller return path should be polled.</summary>
        public static bool ShouldPollControllerReturn(string platformName) {
            return !string.Equals(platformName, "ds", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(platformName, "3ds", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Validates references and authored camera/exposure values before engine access.</summary>
        void ValidateComponentSettings() {
            if (Parent == null || OwnerCore == null || OwnerCore.ObjectManager == null || OwnerCore.RenderManager2D == null) {
                throw new InvalidOperationException("Software path tracer requires an attached initialized core hierarchy.");
            }
            ValidateReference(OutputSpriteEntityReference, "output sprite");
            ValidateReference(SppTextEntityReference, "SPP text");
            ValidateReference(ElapsedTextEntityReference, "elapsed text");
            ValidateReference(RaysPerSecondTextEntityReference, "rays-per-second text");
            if (!float.IsFinite(Exposure) || Exposure <= 0f) {
                throw new InvalidOperationException("Software path tracer exposure must be finite and positive.");
            }
        }

        /// <summary>Resolves exactly one entity/component matching a stable runtime scene id.</summary>
        [NativeBorrowedReturn]
        T FindRequiredComponent<T>(SceneEntityReference entityReference, string description, out Entity resolvedEntity) where T : Component {
            resolvedEntity = null;
            int matches = 0;
            T resolvedComponent = null;
            List<Entity> entities = OwnerCore.ObjectManager.Entities;
            for (int entityIndex = 0; entityIndex < entities.Count; entityIndex++) {
                Entity candidate = entities[entityIndex];
                if (FindSceneEntityRuntimeIdOrZero(candidate) != entityReference.EntityId) {
                    continue;
                }

                matches++;
                resolvedEntity = candidate;
                if (candidate.Components != null) {
                    for (int componentIndex = 0; componentIndex < candidate.Components.Count; componentIndex++) {
                        if (candidate.Components[componentIndex] is T component) {
                            if (resolvedComponent != null) {
                                throw new InvalidOperationException($"Software path tracer {description} entity contains duplicate required components.");
                            }
                            resolvedComponent = component;
                        }
                    }
                }
            }

            if (matches == 0) {
                throw new InvalidOperationException($"Software path tracer could not resolve {description} scene entity id {entityReference.EntityId}.");
            }
            if (matches > 1) {
                throw new InvalidOperationException($"Software path tracer {description} scene entity id {entityReference.EntityId} is duplicated.");
            }
            if (resolvedComponent == null) {
                throw new InvalidOperationException($"Software path tracer {description} entity must contain the required component.");
            }
            return resolvedComponent;
        }

        /// <summary>Validates a non-null, non-zero serialized entity reference.</summary>
        static void ValidateReference(SceneEntityReference entityReference, string description) {
            if (entityReference == null || entityReference.EntityId == 0u) {
                throw new InvalidOperationException($"Software path tracer requires a non-zero {description} entity reference.");
            }
        }

        /// <summary>Returns one candidate's stable runtime scene id, or zero when absent.</summary>
        static uint FindSceneEntityRuntimeIdOrZero(Entity entity) {
            if (entity == null || entity.Components == null) {
                return 0u;
            }
            for (int componentIndex = 0; componentIndex < entity.Components.Count; componentIndex++) {
                if (entity.Components[componentIndex] is SceneEntityRuntimeIdComponent runtimeIdComponent) {
                    return runtimeIdComponent.SceneEntityId;
                }
            }
            return 0u;
        }

        /// <summary>Refreshes the three diagnostics only when a throttled or immediate refresh is due.</summary>
        void RefreshHud(bool force) {
            if (sppText == null || elapsedText == null || raysPerSecondText == null) {
                return;
            }

            double elapsed = ElapsedTraceSeconds;
            int spp = CompletedSpp;
            SoftwarePathTraceSessionState currentState = SessionState;
            if (!force && !ShouldRefreshHud(elapsed, spp, currentState, lastHudRefreshSeconds, lastHudSpp, lastHudState)) {
                return;
            }
            if (currentState == SoftwarePathTraceSessionState.Failed) {
                string failure = componentFailureMessage;
                if (session != null && !string.IsNullOrWhiteSpace(session.FailureMessage)) {
                    failure = session.FailureMessage;
                }
                if (string.IsNullOrWhiteSpace(failure)) {
                    failure = CreateComponentFailureMessage();
                }
                sppText.Text = "Trace error: " + failure;
            }
            else {
                sppText.Text = FormatSpp(spp);
            }
            elapsedText.Text = FormatElapsed(elapsed);
            raysPerSecondText.Text = FormatRaysPerSecond(RaysPerSecond);
            lastHudRefreshSeconds = elapsed;
            lastHudSpp = spp;
            lastHudState = currentState;
        }

        /// <summary>Clears the output sprite first, then releases all session-owned resources.</summary>
        void ClearOutputTextureAndDisposeSession() {
            if (outputSprite != null) {
                outputSprite.Texture = null;
            }
            NativeOwnership.DisposeAndRelease(ref session);
            outputSprite = null;
            sppText = null;
            elapsedText = null;
            raysPerSecondText = null;
        }

        /// <summary>Consumes Return once, clears the output, and resolves the DemoDisc main menu transition once.</summary>
        void RequestReturnToMainMenu() {
            if (returnRequested) {
                return;
            }
            returnRequested = true;
            ClearOutputTextureAndDisposeSession();
            string sceneId = DemoDiscMainMenuSceneResolver.ResolveRuntimeSceneId();
            OwnerCore.SceneManager.RequestSceneTransition(sceneId);
        }

        /// <summary>Builds one stable component-side initialization error.</summary>
        static string CreateComponentFailureMessage() {
            return "Software path tracing failed.";
        }
    }
}
