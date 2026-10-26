using System.Reflection;
using System.Text.Json;
using DemoDisc.rendering;
using DemoDisc.testing;
using helengine.baseplatform.Definitions;

namespace DemoDisc.EditorTools.tests {
    /// <summary>Exercises real scene factories, serialization and platform pruning without writing the source project.</summary>
    public sealed class DualScreenSceneReferenceTests {

        /// <summary>Publishes the complete menu and resolves platform clones without changing label identity, layout or native pixels.</summary>
        [Theory]
        [InlineData("ps1")]
        [InlineData("windows")]
        [InlineData("ps2")]
        [InlineData("n64")]
        public void Published_menu_keeps_all_labels_and_uses_ps1_single_pass_text(string platformId) {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT");
            if (string.IsNullOrWhiteSpace(temporary)) throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT.");
            string fixtureRoot = Path.GetFullPath(Path.Combine(temporary, "demodisc-menu-fixture"));
            Assert.Equal(Path.GetFullPath(temporary).TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(fixtureRoot));
            // Remove only this test's fixed fixture so earlier uppercase directory names
            // cannot survive on case-insensitive hosts and contaminate canonical-path assertions.
            if (Directory.Exists(fixtureRoot)) Directory.Delete(fixtureRoot, true);
            Directory.CreateDirectory(Path.Combine(fixtureRoot, "settings"));
            File.Copy(DemoDiscTestProject.GetPath("settings", "platform-groups.json"), Path.Combine(fixtureRoot, "settings", "platform-groups.json"), true);
            DemoDisc.menu.MenuDefinition menu = new DemoDiscDesktopMenuDefinitionFactory().Create();
            foreach (string relative in new[] { menu.BodyFontPath, menu.TitleFontPath, menu.CarouselFontPath, menu.OverlayImage.TexturePath, "textures/menu/main_menu_background.png", "animations/DemoDiscLogoIdle.hanim" }) {
                foreach (string suffix in new[] { "", ".hmeta", ".hasset" }) {
                    string source = DemoDiscTestProject.GetPath("assets", relative + suffix);
                    if (!File.Exists(source)) continue;
                    string target = Path.Combine(fixtureRoot, "assets", relative + suffix);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(source, target, true);
                }
            }
            using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(fixtureRoot);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixtureRoot);
            using EditorAuthoringTransaction transaction = session.BeginTransaction();
            GeneratedAuthoringSceneDefinition definition = new DemoDiscStandardMainMenuSceneFactory(session)
                .CreateSceneDefinition("DemoDisc.menu.DemoDiscMenuDefinitionProvider, DemoDisc", menu);
            new GeneratedAuthoringSceneWriteService(null, session, transaction).WriteScene(definition);
            transaction.Commit();
            int duplicateRepairs = session.RepairReport.Records.Count(x => x.Kind == EditorAssetRepairKind.DuplicateIdReassignment);
            using (EditorAuthoringTransaction repeated = session.BeginTransaction()) {
                GeneratedAuthoringSceneDefinition next = new DemoDiscStandardMainMenuSceneFactory(session)
                    .CreateSceneDefinition("DemoDisc.menu.DemoDiscMenuDefinitionProvider, DemoDisc", menu);
                new GeneratedAuthoringSceneWriteService(null, session, repeated).WriteScene(next);
                repeated.Commit();
            }
            Assert.Equal(duplicateRepairs, session.RepairReport.Records.Count(x => x.Kind == EditorAssetRepairKind.DuplicateIdReassignment));
            string scenePath = Path.Combine(fixtureRoot, "assets", DemoDiscStandardMainMenuSceneFactory.SceneId);
            using FileStream stream = File.OpenRead(scenePath);
            SceneAsset scene = Assert.IsType<SceneAsset>(global::helengine.editor.AssetSerializer.Deserialize(stream));
            Assert.Equal("scenes/DemoDiscMainMenu.helen", scene.Id);
            Assert.Equal(ProjectAuthoringAssetIdentityCatalog.GetSceneIdentity(DemoDiscStandardMainMenuSceneFactory.SceneId), scene.AuthoringAssetId);
            SceneAssetReference[] fontReferences = scene.AssetReferences.Where(x => x.RelativePath.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.Equal(3, fontReferences.Length);
            foreach (SceneAssetReference reference in fontReferences) {
                Assert.StartsWith("fonts/", reference.RelativePath, StringComparison.Ordinal);
                using JsonDocument metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixtureRoot, "assets", reference.RelativePath + ".hmeta")));
                Assert.Equal(metadata.RootElement.GetProperty("assetId").GetString(), reference.AssetId);
            }
            SceneEntityAsset[] common = Flatten(scene.RootEntities).ToArray();
            Dictionary<string, DemoDisc.menu.MenuItemDefinition> expected = menu.Panels.SelectMany(panel => panel.Items).ToDictionary(item => "item-label-" + item.ItemId);
            Assert.Equal(44, expected.Count);
            ComponentPersistenceRegistry registry = GeneratedScenePersistenceRegistryFactory.Create();
            object targetTransform = null;
            MethodInfo resolveRecord = null;
            EditorOverrideScopeResolver scopeResolver = EditorOverrideScopeResolver.Load(fixtureRoot);
            TextComponent ReadText(SceneEntityAsset entity) {
                SceneComponentAssetRecord record = Assert.Single(entity.Components, x => x.ComponentTypeId == "helengine.TextComponent");
                if (targetTransform != null) {
                    EditorOverrideScope target = scopeResolver.BuildTargetPath(entity.OverrideLevelOrder ?? EditorOverrideLevelOrder.Default, platformId, "debug");
                    record = (SceneComponentAssetRecord)resolveRecord.Invoke(targetTransform, new object[] { record, target, null });
                }
                record = new ComponentPlatformOverridePayloadService().UnwrapBaseRecord(record);
                return Assert.IsType<TextComponent>(registry.GetDescriptor(record.ComponentTypeId).DeserializeComponent(record, new EntitySaveComponent(), null));
            }
            Dictionary<uint, TextComponent> originals = common.Where(x => expected.ContainsKey(x.Name)).ToDictionary(x => x.Id, ReadText);
            Assert.Equal(expected.Count, originals.Count);
            using EditorPlatformBuildScenePackager packager = new EditorPlatformBuildScenePackager(fixtureRoot, Array.Empty<IAssetImporterRegistration>(), platformId, graph.ShaderLibrary, "debug");
            targetTransform = typeof(EditorPlatformBuildScenePackager).GetField("TransformService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(packager);
            resolveRecord = targetTransform.GetType().GetMethod("ResolveTargetPlatformComponentRecord", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo apply = typeof(EditorPlatformBuildScenePackager).GetMethod("ApplyTargetPlatformComponentOverrides", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (SceneEntityAsset entity in common) apply.Invoke(packager, new object[] { entity });
            foreach (SceneEntityAsset entity in common.Where(x => expected.ContainsKey(x.Name))) {
                TextComponent before = originals[entity.Id], after = ReadText(entity);
                Assert.Equal(expected[entity.Name].Label, after.Text);
                Assert.Equal(before.Size, after.Size);
                Assert.Equal(before.FontScale, after.FontScale);
                Assert.Equal(before.NativeFontPixels, after.NativeFontPixels);
                Assert.Equal(before.Alignment, after.Alignment);
                Assert.Equal(before.Color, after.Color);
                Assert.Equal(before.OutlineColor, after.OutlineColor);
                Assert.Equal(before.ShadowOffset, after.ShadowOffset);
                Assert.Equal(platformId == "ps1" ? 0f : 2f, after.OutlineScale);
                Assert.Equal(2f, before.OutlineScale);
            }
            Assert.Equal(44, common.Count(x => x.Components.Any(c => c.ComponentTypeId == DemoDisc.menu.MenuItemComponent.SerializedComponentTypeId)));
            foreach (SceneEntityAsset title in common.Where(x => x.Name is "DemoDiscTitleHelengineText" or "DemoDiscTitleDemoDiscText"))
                Assert.Equal(2f, ReadText(title).OutlineScale);
        }


        /// <summary>All twenty-five authored PBR pairs retain their settings; only PS1 uses flat shading.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Gallery_material_is_unlit_only_on_ps1_and_preserves_all_pairs(bool publish) {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT");
            if (string.IsNullOrWhiteSpace(temporary)) throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT to the fixed temporary platform directory.");
            string fixtureRoot = Path.Combine(temporary, "demodisc-dual-screen-fixture");
            using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(fixtureRoot);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixtureRoot);
            using EditorAuthoringTransaction transaction = session.BeginTransaction();
            PbrMaterialGalleryMaterialFactory factory = new PbrMaterialGalleryMaterialFactory(session, transaction);
            MethodInfo create = typeof(PbrMaterialGalleryMaterialFactory).GetMethod("CreateGeneratedMaterialDefinition", BindingFlags.Instance | BindingFlags.NonPublic);
            if (publish) {
                factory.WriteMaterialAssets(fixtureRoot);
                transaction.Commit();
            }
            HashSet<string> identities = new HashSet<string>(StringComparer.Ordinal);
            for (int metallic = 0; metallic < 5; metallic++) for (int roughness = 0; roughness < 5; roughness++) {
                GeneratedMaterialAssetDefinition definition = (GeneratedMaterialAssetDefinition)create.Invoke(factory, new object[] { metallic, roughness });
                Assert.True(identities.Add(definition.MaterialAsset.Id));
                Dictionary<string, (string Schema, Dictionary<string, string> Fields)> platforms;
                if (publish) {
                    string path = Path.Combine(fixtureRoot, "assets", "materials", "rendering", "pbr_gallery", "M" + metallic + "R" + roughness + ".hasset");
                    Assert.True(new MaterialAssetSettingsService(fixtureRoot).TryLoad(path, out MaterialAssetImportSettings settings));
                    Assert.True(File.Exists(path + ".ps1.hasset"));
                    platforms = settings.Processor.Platforms.ToDictionary(x => x.Key, x => (x.Value.SchemaId, new Dictionary<string, string>(x.Value.FieldValues)));
                } else platforms = definition.Platforms.ToDictionary(x => x.Key, x => (x.Value.SchemaId, new Dictionary<string, string>(x.Value.FieldValues)));
                Assert.True(platforms.ContainsKey("ps1"), "Gallery requires a PS1 unlit override to keep all 25 spheres within the native Gouraud pool.");
                Assert.Equal("ps1-opaque-v1", platforms["ps1"].Schema);
                Assert.Equal("unlit", platforms["ps1"].Fields["lighting-mode"]);
                Assert.Equal("opaque", platforms["ps1"].Fields["alpha-mode"]);
                Assert.Equal("false", platforms["ps1"].Fields["double-sided"]);
                string gray = (60 + 35 * metallic).ToString("X2");
                Assert.Equal("#" + gray + gray + gray + "FF", platforms["ps1"].Fields["base-color"]);
                Assert.Equal(new[] { "ds", "gamecube", "ps1", "ps2", "psp", "webgpu", "windows" }, platforms.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray());
                foreach (string platform in new[] { "windows", "webgpu", "psp" }) {
                    Assert.Equal("standard-shader", platforms[platform].Schema);
                    Assert.Equal((metallic / 4f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), platforms[platform].Fields["metallic"]);
                    Assert.Equal((roughness / 4f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), platforms[platform].Fields["roughness"]);
                    Assert.False(platforms[platform].Fields.ContainsKey("lighting-mode"));
                }
                Assert.Equal("lit", platforms["gamecube"].Fields["lighting-mode"]);
                Assert.Equal("lit", platforms["ds"].Fields["lighting-mode"]);
                Assert.Equal("ps2-simple-lit-textured", platforms["ps2"].Schema);
            }
            Assert.Equal(25, identities.Count);
        }

        /// <summary>The PS1 material may omit lighting without changing the matrix showcase's seven transform phases.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Matrix_material_is_unlit_only_on_ps1_and_preserves_transform_animation(bool publish) {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT");
            if (string.IsNullOrWhiteSpace(temporary)) throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT to the fixed temporary platform directory.");
            string fixtureRoot = Path.Combine(temporary, "demodisc-dual-screen-fixture");
            using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(fixtureRoot);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixtureRoot);
            using EditorAuthoringTransaction transaction = session.BeginTransaction();
            MatrixRenderSceneFactory factory = new MatrixRenderSceneFactory(session, transaction);
            Dictionary<string, (string Schema, Dictionary<string, string> Fields)> platforms;
            if (publish) {
                factory.WriteMaterialAssets(fixtureRoot);
                transaction.Commit();
                string materialPath = Path.Combine(fixtureRoot, "assets", "materials", "rendering", "matrix_render", "Hero.hasset");
                Assert.True(new MaterialAssetSettingsService(fixtureRoot).TryLoad(materialPath, out MaterialAssetImportSettings settings));
                Assert.True(File.Exists(materialPath + ".ps1.hasset"));
                platforms = settings.Processor.Platforms.ToDictionary(x => x.Key, x => (x.Value.SchemaId, new Dictionary<string, string>(x.Value.FieldValues)));
            } else {
                MethodInfo create = typeof(MatrixRenderSceneFactory).GetMethod("CreateGeneratedMaterialDefinition", BindingFlags.Instance | BindingFlags.NonPublic);
                GeneratedMaterialAssetDefinition definition = (GeneratedMaterialAssetDefinition)create.Invoke(factory, null);
                platforms = definition.Platforms.ToDictionary(x => x.Key, x => (x.Value.SchemaId, new Dictionary<string, string>(x.Value.FieldValues)));
            }
            Assert.True(platforms.ContainsKey("ps1"), "Matrix material requires an explicit PS1 unlit override for its non-uniform scale animation.");
            Assert.Equal("ps1-opaque-v1", platforms["ps1"].Schema);
            Assert.Equal("unlit", platforms["ps1"].Fields["lighting-mode"]);
            Assert.Equal("#E6524AFF", platforms["ps1"].Fields["base-color"]);
            Assert.Equal("opaque", platforms["ps1"].Fields["alpha-mode"]);
            Assert.Equal(new[] { "gamecube", "ps1", "ps2", "psp", "windows" }, platforms.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray());
            foreach (string target in new[] { "windows", "ps2", "psp" }) Assert.False(platforms[target].Fields.ContainsKey("lighting-mode"));
            Assert.Equal("lit", platforms["gamecube"].Fields["lighting-mode"]);
            Assert.Equal("standard-shader", platforms["windows"].Schema);
            Assert.Equal("ps2-simple-lit", platforms["ps2"].Schema);
            Assert.Equal("gamecube-standard", platforms["gamecube"].Schema);
            Assert.Equal("standard-shader", platforms["psp"].Schema);
            foreach (var platform in platforms.Values) Assert.Equal("#E6524AFF", platform.Fields["base-color"]);
            MethodInfo createHero = typeof(MatrixRenderSceneFactory).GetMethod("CreateHeroEntity", BindingFlags.Instance | BindingFlags.NonPublic);
            Entity hero = (Entity)createHero.Invoke(factory, new object[] { new RenderingTestRuntimeModel(), new RuntimeMaterial() });
            MatrixRenderComponent animation = Assert.Single(hero.Components.OfType<MatrixRenderComponent>());
            Assert.Equal(new float3(2, 2, 2), hero.LocalScale);
            Assert.Equal(new float3(2, 2, 2), animation.BaseLocalScale);
            Assert.Equal(new float3(4, 1, 2), animation.ScaledLocalScale);
            Assert.Equal(new float3(0, 0, 5), animation.MotionOffset);
            Assert.Equal(1.5d, animation.PhaseDurationSeconds);
        }

        /// <summary>Material writes must use the existing assets directory spelling even on a case-insensitive host.</summary>
        [Theory]
        [InlineData("matrix_render", 1)]
        [InlineData("colored_cube_grid", 16)]
        [InlineData("textured_cube_grid", 16)]
        public void Generated_material_destinations_keep_the_canonical_directory_case(string factoryId, int materialCount) {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT");
            if (string.IsNullOrWhiteSpace(temporary)) throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT to the fixed temporary platform directory.");
            string fixtureRoot = Path.Combine(temporary, "demodisc-dual-screen-fixture");
            using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(fixtureRoot);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixtureRoot);
            using EditorAuthoringTransaction transaction = session.BeginTransaction();
            if (factoryId == "matrix_render") {
                new MatrixRenderSceneFactory(session, transaction).WriteMaterialAssets(fixtureRoot);
            } else if (factoryId == "colored_cube_grid") {
                new ColoredCubeGridSceneFactory(session, transaction).WriteMaterialAssets(fixtureRoot);
            } else {
                TexturedCubeGridSceneFactory factory = new TexturedCubeGridSceneFactory(session, transaction);
                MethodInfo write = typeof(TexturedCubeGridSceneFactory).GetMethod("WriteMaterialAsset", BindingFlags.Instance | BindingFlags.NonPublic);
                for (int index = 0; index < materialCount; index++) write.Invoke(factory, new object[] { fixtureRoot, index });
            }
            string journalPath = Path.Combine(fixtureRoot, "cache", "editor", "authoring-transactions", transaction.TransactionId, "transaction.json");
            using JsonDocument journal = JsonDocument.Parse(File.ReadAllText(journalPath));
            string[] destinations = journal.RootElement.GetProperty("entries").EnumerateArray()
                .Select(entry => entry.GetProperty("destinationRelativePath").GetString()).ToArray();
            Assert.True(destinations.Length >= materialCount);
            foreach (string destination in destinations) {
                string prefix = "materials/rendering/" + factoryId + "/";
                Assert.True(destination.StartsWith(prefix, StringComparison.Ordinal), "Noncanonical material destination: " + destination);
            }
            for (int index = 0; index < materialCount; index++) {
                string fileName = factoryId == "matrix_render" ? "Hero.hasset" : "Cube" + index.ToString("00") + ".hasset";
                string relative = "materials/rendering/" + factoryId + "/" + fileName;
                Assert.Contains(relative, destinations, StringComparer.Ordinal);
                string existingDirectory = Path.GetDirectoryName(DemoDiscTestProject.GetPath("assets", relative));
                Assert.Contains(fileName, Directory.EnumerateFiles(existingDirectory).Select(Path.GetFileName), StringComparer.Ordinal);
            }
            // Successful publication also exercises the strict native-identity claim validation.
            transaction.Commit();
        }

        /// <summary>Generated material inputs must let the published cook policy resolve the runtime texture filename.</summary>
        [Theory]
        [InlineData("cube-grid")]
        [InlineData("pbr-textured")]
        public void Generated_material_uses_published_texture_naming_and_keeps_stale_path_validation(string factoryId) {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT");
            if (string.IsNullOrWhiteSpace(temporary)) throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT to the fixed temporary platform directory.");
            string fixtureRoot = Path.Combine(temporary, "demodisc-dual-screen-fixture");
            using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(fixtureRoot);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixtureRoot);
            using EditorAuthoringTransaction transaction = session.BeginTransaction();
            object factory = factoryId == "cube-grid" ? new TexturedCubeGridSceneFactory(session, transaction) : new PbrTexturedShowcaseMaterialFactory(session, transaction);
            MethodInfo create = factory.GetType().GetMethod(factoryId == "cube-grid" ? "CreateGeneratedMaterialDefinition" : "CreateDefinition", BindingFlags.Instance | BindingFlags.NonPublic);
            GeneratedMaterialAssetDefinition material = (GeneratedMaterialAssetDefinition)create.Invoke(factory, factoryId == "cube-grid" ? new object[] { 0 } : new object[] { "test-material", "diffuse-texture-id", "roughness-texture-id", "0.0" });
            PlatformAssetCookCapabilityDefinition capability = new PlatformAssetCookCapabilityDefinition("texture", "texture", PlatformAssetCookOwnershipKind.BuilderOwned, "texture", "", null, ".hetex", PlatformAssetNamingPolicy.RuntimeAssetIdHex16, null);
            PlatformDefinition platform = new PlatformDefinition("ds", "DS", [], [], [], [], [], [], [], [], assetCookCapabilities: [capability]);
            using EditorPlatformBuildScenePackager packager = new EditorPlatformBuildScenePackager(fixtureRoot, Array.Empty<IAssetImporterRegistration>(), platform, graph.ShaderLibrary);
            object transform = typeof(EditorPlatformBuildScenePackager).GetField("TransformService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(packager);
            MethodInfo apply = transform.GetType().GetMethod("ApplyImportedTextureCookField", BindingFlags.Instance | BindingFlags.NonPublic);
            Dictionary<string, string> fields = new Dictionary<string, string>(material.Platforms["ds"].FieldValues);
            apply.Invoke(transform, new object[] { fields, material.MaterialAsset });
            string textureId = fields["texture-id"];
            Assert.Equal("cooked/imported/" + RuntimeAssetIdGenerator.Generate(textureId).ToString("x16") + ".hetex", fields["texture-relative-path"]);
            fields["texture-relative-path"] = "cooked/imported/" + textureId;
            TargetInvocationException failure = Assert.Throws<TargetInvocationException>(() => apply.Invoke(transform, new object[] { fields, material.MaterialAsset }));
            Assert.Contains("noncanonical imported texture path", Assert.IsType<InvalidOperationException>(failure.InnerException).Message);
        }

        /// <summary>The complete rendering set; every row uses its production scene factory.</summary>
        public static TheoryData<string> RenderingScenes => new TheoryData<string> {
            "cube_test", "colored_cube_grid", "textured_cube_grid", "axis_test", "axis_test2",
            "test_scene_matrix_render", "directional_shadow_plaza", "pbr_material_gallery",
            "pbr_textured_showcase", "pbr_shadow_theater", "software_path_tracer",
            "ray_tracing_teapot", "ray_tracing_spheres", "ray_tracing_soft_shadows"
        };

        /// <summary>Every target clone must keep its references and remove only the authored unsupported lighting.</summary>
        [Theory]
        [MemberData(nameof(RenderingScenes))]
        public void Generated_rendering_scene_keeps_references_and_supported_lights_in_target_clones(string sceneId) {
            string temporary = Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT");
            if (string.IsNullOrWhiteSpace(temporary)) throw new InvalidOperationException("Set HELENGINE_TEST_TEMP_ROOT to the fixed temporary platform directory.");
            string fixtureRoot = Path.Combine(temporary, "demodisc-dual-screen-fixture");
            Directory.CreateDirectory(Path.Combine(fixtureRoot, "settings"));
            File.Copy(DemoDiscTestProject.GetPath("settings", "platform-groups.json"), Path.Combine(fixtureRoot, "settings", "platform-groups.json"), true);
            string icons = DemoDiscTestProject.GetPath("assets", "textures", "instructions", "controls", "generated");
            foreach (string source in Directory.EnumerateFiles(icons, "*", SearchOption.AllDirectories)) {
                string destination = Path.Combine(fixtureRoot, "assets", "textures", "instructions", "controls", "generated", Path.GetRelativePath(icons, source));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination, true);
            }
            foreach (string relative in new[] { DemoDiscSceneUiFont.RelativePath, HandheldBottomScreenChromeBlueprintGenerator.BlueprintRelativePath, "blueprints/ui/ConsoleCameraLightInstructions.hblueprint", "models/rendering/axis_test/directional_light_arrow.obj", "materials/rendering/axis_test/Marker.hasset" }) {
                foreach (string suffix in new[] { "", ".hmeta", ".hasset" }) {
                    string source = DemoDiscTestProject.GetPath("assets", relative + suffix);
                    if (!File.Exists(source)) continue;
                    string destination = Path.Combine(fixtureRoot, "assets", relative + suffix);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    File.Copy(source, destination, true);
                }
            }
            using RenderingTestGeneratedAssetGraph graph = new RenderingTestGeneratedAssetGraph(fixtureRoot);
            FontAsset font = new FontAsset(new FontInfo("ReferenceFixture", 16, 4f), null, new Dictionary<char, FontChar>(), 16f, 1, 1);
            graph.RendererResources.SetDefaultFontAsset(font);
            IEditorProjectAuthoringSession session = graph.CreateAuthoringSession(fixtureRoot);
            using EditorAuthoringTransaction transaction = session.BeginTransaction();
            bool sphereScene = sceneId is "directional_shadow_plaza" or "pbr_material_gallery" or "pbr_shadow_theater";
            RuntimeModel sphere = sphereScene ? graph.ModelCache.GetRuntimeModel(EngineGeneratedModelCache.SphereAssetId) : null;
            bool staticScaleScene = sceneId is "directional_shadow_plaza" or "pbr_material_gallery" or "pbr_textured_showcase";
            RuntimeModel cube = staticScaleScene ? graph.ModelCache.GetRuntimeModel(EngineGeneratedModelCache.CubeAssetId) : null;
            RuntimeModel plane = staticScaleScene ? graph.ModelCache.GetRuntimeModel(EngineGeneratedModelCache.PlaneAssetId) : null;
            GeneratedAuthoringSceneDefinition definition = CreateDefinition(sceneId, session, transaction, font, sphere, cube, plane);
            if (staticScaleScene) {
                foreach (bool isPlane in new[] { true, false }) {
                    Entity cpuControl = session.OwningCore.EntityFactory.Create(isPlane ? "CpuPlaneIntegrityControl" : "CpuCubeIntegrityControl");
                    cpuControl.AddComponent(new DemoDisc.Raytracing.SoftwareModelComponent {
                        ModelReference = isPlane ? EngineSceneAssetReferenceFactory.CreatePlaneModel() : EngineSceneAssetReferenceFactory.CreateCubeModel()
                    });
                    definition.RootEntities = definition.RootEntities.Concat(new[] { cpuControl }).ToArray();
                }
            }
            if (sphereScene) {
                transaction.WriteAsset(SoftwareRayTracingMeshFactory.SpherePath, SoftwareRayTracingMeshFactory.CreateSphere());
                Entity cpuControl = session.OwningCore.EntityFactory.Create("CpuSphereIntegrityControl");
                cpuControl.AddComponent(new DemoDisc.Raytracing.SoftwareModelComponent {
                    ModelReference = transaction.CreateReference(SoftwareRayTracingMeshFactory.SpherePath, AssetEntryKind.Model)
                });
                definition.RootEntities = definition.RootEntities.Concat(new[] { cpuControl }).ToArray();
            }
            if (sceneId is "axis_test" or "axis_test2") {
                Entity cpuControl = session.OwningCore.EntityFactory.Create("CpuArrowIntegrityControl");
                cpuControl.AddComponent(new DemoDisc.Raytracing.SoftwareModelComponent {
                    ModelReference = session.CreateFileReference("models/rendering/axis_test/directional_light_arrow.obj", AssetEntryKind.Model)
                });
                definition.RootEntities = definition.RootEntities.Concat(new[] { cpuControl }).ToArray();
            }
            // Mesh assets are fixture dependencies; scene/entity/component construction remains the real factory output.
            foreach (Entity entity in FlattenLive(definition.RootEntities)) {
                foreach (MeshComponent mesh in entity.Components.OfType<MeshComponent>()) {
                    EntitySaveComponent save = Assert.Single(entity.Components.OfType<EntitySaveComponent>());
                    bool arrow = save.GetOrCreateComponentState(mesh).TryGetAssetReference("Model", out SceneAssetReference authoredModel)
                        && authoredModel.RelativePath == "models/rendering/axis_test/directional_light_arrow.obj";
                    if (!arrow) save.SetAssetReference(mesh, "Model", ReferenceEquals(mesh.Model, sphere)
                        ? EngineSceneAssetReferenceFactory.CreateSphereModel() : plane != null && ReferenceEquals(mesh.Model, plane)
                            ? EngineSceneAssetReferenceFactory.CreatePlaneModel() : EngineSceneAssetReferenceFactory.CreateCubeModel());
                    if ((sphereScene && ReferenceEquals(mesh.Model, sphere)) || arrow) {
                        // Geometry is cooked through the production transformer; this fixture
                        // does not compile shaders or test platform material backends.
                        mesh.Materials = Array.Empty<RuntimeMaterial>();
                        new MeshComponentModifierStackService().SetStack(save.GetOrCreateComponentState(mesh), "dc", new[] {
                            new MeshComponentModifier(MeshComponentModifier.TessellateKind) { AtCookTime = false, MaxEdgeLength = 1000 }
                        });
                    }
                    for (int index = 0; index < mesh.Materials.Length; index++) save.SetAssetReference(mesh, "Materials[" + index + "]", EngineSceneAssetReferenceFactory.CreateStandardMaterial());
                }
            }
            new GeneratedAuthoringSceneWriteService(null, session, transaction).WriteScene(definition);
            transaction.Commit();
            string scenePath = Path.Combine(fixtureRoot, "assets", "scenes", "rendering", sceneId + ".helen");
            byte[] savedScene = File.ReadAllBytes(scenePath);
            string[] platforms = sphereScene || staticScaleScene || sceneId is "axis_test" or "axis_test2"
                ? new[] { "ps1", "3ds", "dc", "xbox", "n64", "windows", "ps2" }
                : new[] { "3ds", "dc", "xbox", "n64", "windows", "ps2" };
            foreach (string platformId in platforms) {
                using MemoryStream stream = new MemoryStream(savedScene, false);
                SceneAsset scene = Assert.IsType<SceneAsset>(global::helengine.AssetSerializer.Deserialize(stream));
                SceneEntityAsset[] common = Flatten(scene.RootEntities).ToArray();
                Dictionary<uint, float3> commonScales = common.ToDictionary(entity => entity.Id, entity => entity.LocalScale);
                int meshCount = common.Sum(entity => entity.Components.Count(record => record.ComponentTypeId == "helengine.MeshComponent"));
                uint[] spotOwners = common.Where(entity => entity.Components.Any(record => record.ComponentTypeId == "helengine.SpotLightComponent")).Select(entity => entity.Id).ToArray();
                using EditorPlatformBuildScenePackager packager = new EditorPlatformBuildScenePackager(fixtureRoot,
                    PortableImporterFactory.CreateDefault().OfType<ModelImporterRegistration>().Cast<IAssetImporterRegistration>().ToArray(), platformId, graph.ShaderLibrary, "debug");
                typeof(EditorPlatformBuildScenePackager).GetMethod("PruneEntitySubtreesForTargetPlatform", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(packager, new object[] { scene });
                MethodInfo applyComponents = typeof(EditorPlatformBuildScenePackager).GetMethod("ApplyTargetPlatformComponentOverrides", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo applyTransform = typeof(EditorPlatformBuildScenePackager).GetMethod("ApplyTargetPlatformTransformOverride", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (SceneEntityAsset entity in Flatten(scene.RootEntities)) {
                    applyTransform.Invoke(packager, new object[] { entity });
                    applyComponents.Invoke(packager, new object[] { entity });
                }
                SceneEntityAsset[] effective = Flatten(scene.RootEntities).ToArray();
                Assert.Equal(meshCount, effective.Sum(entity => entity.Components.Count(record => record.ComponentTypeId == "helengine.MeshComponent")));
                foreach (uint ownerId in spotOwners) Assert.Contains(effective, entity => entity.Id == ownerId);
                bool restricted = platformId is "dc" or "xbox" or "n64";
                SceneComponentAssetRecord[] lights = effective.SelectMany(entity => entity.Components).Where(record => record.ComponentTypeId is "helengine.SpotLightComponent" or "helengine.PointLightComponent").ToArray();
                if (restricted) Assert.Empty(lights);
                if (sceneId == "pbr_shadow_theater") {
                    Assert.Single(spotOwners);
                    Assert.Equal(restricted ? 0 : 1, lights.Count(record => record.ComponentTypeId == "helengine.SpotLightComponent"));
                    Assert.Single(effective.SelectMany(entity => entity.Components).Where(record => record.ComponentTypeId == "helengine.DirectionalLightComponent"));
                }
                AssertReferencesResolve(scene, packager, fixtureRoot, platformId, sceneId);
                if (staticScaleScene) AssertPlayStationStaticScales(scene, packager, fixtureRoot, platformId, commonScales);
                if (sphereScene) AssertSphereVariants(scene, packager, fixtureRoot, platformId);
                if (sceneId is "axis_test" or "axis_test2") AssertArrowVariants(scene, packager, fixtureRoot, platformId);
                if (sceneId is "axis_test" or "axis_test2") AssertAxisStaticScales(scene, packager, fixtureRoot, platformId, commonScales);
            }
        }

        /// <summary>Static PS1 build variants keep positions, inverse-transpose normals, UVs, materials and CPU consumers.</summary>
        static void AssertPlayStationStaticScales(SceneAsset scene, EditorPlatformBuildScenePackager packager, string fixtureRoot, string platformId, Dictionary<uint, float3> commonScales) {
            string[] names = { "DirectionalShadowPlazaGround", "DirectionalShadowPlazaShadowMast", "DirectionalShadowPlazaWestTower", "DirectionalShadowPlazaCentralTower", "DirectionalShadowPlazaEastTower", "PbrMaterialGalleryGround", "PbrTexturedShowcaseGround" };
            SceneEntityAsset[] affected = Flatten(scene.RootEntities).Where(entity => names.Contains(entity.Name)).ToArray();
            Assert.Equal(scene.Id.Contains("directional_shadow_plaza", StringComparison.Ordinal) ? 5 : 1, affected.Length);
            object transform = typeof(EditorPlatformBuildScenePackager).GetField("TransformService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(packager);
            string output = Path.Combine(fixtureRoot, "model-validation", platformId);
            foreach (SceneEntityAsset entity in affected) {
                float3 scale = commonScales[entity.Id];
                Assert.Equal(platformId == "ps1" ? float3.One : scale, entity.LocalScale);
                SceneComponentAssetRecord record = entity.Components.Single(component => component.ComponentTypeId == "helengine.MeshComponent");
                SceneComponentAssetRecord geometry = GeometryConsumerWithInheritedMaterials(transform, record, entity);
                using ModelAsset actual = ReadCookedModel(transform, geometry, entity, output, typeof(MeshComponent), nameof(MeshComponent.Model));
                using ModelAsset original = entity.Name.EndsWith("Ground", StringComparison.Ordinal)
                    ? ModelUtils.GeneratePlaneMesh(float3.Zero, float3.One) : ModelUtils.GenerateCubeMesh(float3.Zero, float3.One);
                AssertScaledTrianglesEqual(original, actual, platformId == "ps1" ? scale : float3.One);
            }
            foreach (bool plane in new[] { true, false }) {
                SceneEntityAsset cpu = Flatten(scene.RootEntities).Single(entity => entity.Name == (plane ? "CpuPlaneIntegrityControl" : "CpuCubeIntegrityControl"));
                SceneComponentAssetRecord record = cpu.Components.Single(component => component.ComponentTypeId.Contains(nameof(DemoDisc.Raytracing.SoftwareModelComponent), StringComparison.Ordinal));
                using ModelAsset actual = ReadCookedModel(transform, record, cpu, output, typeof(DemoDisc.Raytracing.SoftwareModelComponent), "ModelReference");
                using ModelAsset original = plane ? ModelUtils.GeneratePlaneMesh(float3.Zero, float3.One) : ModelUtils.GenerateCubeMesh(float3.Zero, float3.One);
                AssertScaledTrianglesEqual(original, actual, float3.One);
            }
        }

        /// <summary>Checks the real effective material references, then isolates model cooking from fixture shader compilation.</summary>
        static SceneComponentAssetRecord GeometryConsumerWithInheritedMaterials(object transform, SceneComponentAssetRecord record, SceneEntityAsset entity) {
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            SceneComponentPackagingTransformContext context = new SceneComponentPackagingTransformContext(float3.One, float3.Zero, float4.Identity,
                entity.HasOverrideLevelOrder ? entity.OverrideLevelOrder : null);
            object target = transform.GetType().GetMethod("BuildTargetPath", flags).Invoke(transform, new object[] { context });
            object[] arguments = { record, target, null };
            SceneComponentAssetRecord effective = (SceneComponentAssetRecord)transform.GetType().GetMethod("ResolveTargetPlatformComponentRecord", flags).Invoke(transform, arguments);
            IComponentPersistenceDescriptor descriptor = new ComponentPersistenceRegistry().GetDescriptor(record.ComponentTypeId);
            EntitySaveComponent save = new EntitySaveComponent();
            MeshComponent mesh = Assert.IsType<MeshComponent>(descriptor.DeserializeComponent(effective, save, null));
            transform.GetType().GetMethod("RestoreTargetPlatformAssetReferences", flags).Invoke(transform, new object[] { save, mesh, arguments[2] });
            EntityComponentSaveState state = save.GetOrCreateComponentState(mesh);
            EntitySaveComponent commonSave = new EntitySaveComponent();
            Component common = descriptor.DeserializeComponent(new ComponentPlatformOverridePayloadService().UnwrapBaseRecord(record), commonSave, null);
            string[] MaterialReferences(EntityComponentSaveState value) => value.EnumerateNamedAssetReferences()
                .Where(pair => pair.Key.StartsWith("Materials[", StringComparison.Ordinal))
                .Select(pair => pair.Key + ":" + pair.Value.SourceKind + ":" + pair.Value.AssetId + ":" + pair.Value.RelativePath).OrderBy(value => value).ToArray();
            string[] expected = MaterialReferences(commonSave.GetOrCreateComponentState(common));
            Assert.NotEmpty(expected);
            Assert.Equal(expected, MaterialReferences(state));
            mesh.Materials = Array.Empty<RuntimeMaterial>();
            return descriptor.SerializeComponent(mesh, record.ComponentIndex, state);
        }

        /// <summary>PS1 static variants preserve world geometry while removing unrepresentable GTE matrix scales.</summary>
        static void AssertAxisStaticScales(SceneAsset scene, EditorPlatformBuildScenePackager packager, string fixtureRoot, string platformId, Dictionary<uint, float3> commonScales) {
            object transform = typeof(EditorPlatformBuildScenePackager).GetField("TransformService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(packager);
            SceneEntityAsset[] affected = Flatten(scene.RootEntities).Where(entity => entity.Components.Any(record => record.ComponentTypeId == "helengine.MeshComponent")
                && (commonScales[entity.Id].X >= 8 || commonScales[entity.Id].Y >= 8 || commonScales[entity.Id].Z >= 8)).ToArray();
            Assert.Equal(6, affected.Length);
            foreach (SceneEntityAsset entity in affected) {
                float3 scale = commonScales[entity.Id];
                Assert.Equal(platformId == "ps1" ? float3.One : scale, entity.LocalScale);
                if (platformId != "ps1") continue;
                SceneComponentAssetRecord record = entity.Components.Single(component => component.ComponentTypeId == "helengine.MeshComponent");
                using ModelAsset cooked = ReadCookedModel(transform, record, entity, Path.Combine(fixtureRoot, "model-validation", "ps1"), typeof(MeshComponent), nameof(MeshComponent.Model));
                using ModelAsset original = entity.Name.EndsWith("SunArrow", StringComparison.Ordinal)
                    ? ReadCpuArrowModel(scene, transform, fixtureRoot) : ModelUtils.GenerateCubeMesh(float3.Zero, float3.One);
                AssertScaledTrianglesEqual(original, cooked, scale);
            }
        }

        /// <summary>Loads the unchanged CPU arrow through the same production cook transform used by runtime references.</summary>
        static ModelAsset ReadCpuArrowModel(SceneAsset scene, object transform, string fixtureRoot) {
            SceneEntityAsset cpu = Flatten(scene.RootEntities).Single(entity => entity.Name == "CpuArrowIntegrityControl");
            SceneComponentAssetRecord record = cpu.Components.Single(component => component.ComponentTypeId.Contains(nameof(DemoDisc.Raytracing.SoftwareModelComponent), StringComparison.Ordinal));
            return ReadCookedModel(transform, record, cpu, Path.Combine(fixtureRoot, "model-validation", "ps1"), typeof(DemoDisc.Raytracing.SoftwareModelComponent), "ModelReference");
        }

        /// <summary>Compares oriented triangle attributes because the existing Assimp cache optimization reorders OBJ vertices.</summary>
        static void AssertScaledTrianglesEqual(ModelAsset original, ModelAsset cooked, float3 scale) {
            Assert.Equal(original.Positions.Length, cooked.Positions.Length);
            int[] sourceIndices = original.Indices16?.Length > 0 ? original.Indices16.Select(value => (int)value).ToArray() : original.Indices32.Select(value => (int)value).ToArray();
            int[] cookedIndices = cooked.Indices16?.Length > 0 ? cooked.Indices16.Select(value => (int)value).ToArray() : cooked.Indices32.Select(value => (int)value).ToArray();
            Assert.Equal(sourceIndices.Length, cookedIndices.Length);
            bool[] matched = new bool[sourceIndices.Length / 3];
            for (int triangle = 0; triangle < cookedIndices.Length / 3; triangle++) {
                int match = -1;
                for (int candidate = 0; candidate < matched.Length && match < 0; candidate++) {
                    if (matched[candidate]) continue;
                    for (int rotation = 0; rotation < 3 && match < 0; rotation++) {
                        bool equivalent = true;
                        for (int corner = 0; corner < 3; corner++) {
                            if (!ScaledVertexMatches(original, sourceIndices[candidate * 3 + ((corner + rotation) % 3)], cooked, cookedIndices[triangle * 3 + corner], scale)) {
                                equivalent = false;
                                break;
                            }
                        }
                        if (equivalent) match = candidate;
                    }
                }
                Assert.True(match >= 0, "Baked triangle changed positions, normals, UVs or winding: " + triangle);
                matched[match] = true;
            }
            Assert.All(matched, value => Assert.True(value));
        }

        /// <summary>Independently applies static position scale and inverse-transpose normal correction to a source vertex.</summary>
        static bool ScaledVertexMatches(ModelAsset source, int sourceIndex, ModelAsset cooked, int cookedIndex, float3 scale) {
            float3 position = source.Positions[sourceIndex];
            float3 expectedPosition = new float3(position.X * scale.X, position.Y * scale.Y, position.Z * scale.Z);
            float3 normal = source.Normals[sourceIndex];
            double x = (double)normal.X / (double)scale.X;
            double y = (double)normal.Y / (double)scale.Y;
            double z = (double)normal.Z / (double)scale.Z;
            double length = Math.Sqrt(x * x + y * y + z * z);
            float3 expectedNormal = length == 0 ? float3.Zero : new float3(x / length, y / length, z / length);
            return VectorNear(expectedPosition, cooked.Positions[cookedIndex]) && VectorNear(expectedNormal, cooked.Normals[cookedIndex])
                && Math.Abs((double)source.TexCoords[sourceIndex].X - (double)cooked.TexCoords[cookedIndex].X) <= 0.00001
                && Math.Abs((double)source.TexCoords[sourceIndex].Y - (double)cooked.TexCoords[cookedIndex].Y) <= 0.00001;
        }

        /// <summary>Allows only the existing OBJ float serialization rounding in geometric comparisons.</summary>
        static bool VectorNear(float3 expected, float3 actual) {
            return Math.Abs((double)expected.X - (double)actual.X) <= 0.00001
                && Math.Abs((double)expected.Y - (double)actual.Y) <= 0.00001
                && Math.Abs((double)expected.Z - (double)actual.Z) <= 0.00001;
        }

        /// <summary>Imports and cooks the actual authored arrow, checking only Dreamcast receives a bounded render variant.</summary>
        static void AssertArrowVariants(SceneAsset scene, EditorPlatformBuildScenePackager packager, string fixtureRoot, string platformId) {
            SceneEntityAsset entity = Flatten(scene.RootEntities).Single(candidate => candidate.Name is "AxisTestSunArrow" or "AxisTest2SunArrow");
            SceneComponentAssetRecord mesh = entity.Components.Single(record => record.ComponentTypeId == "helengine.MeshComponent");
            object transform = typeof(EditorPlatformBuildScenePackager).GetField("TransformService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(packager);
            string source = Path.Combine(fixtureRoot, "assets/models/rendering/axis_test/directional_light_arrow.obj");
            byte[] original = File.ReadAllBytes(source);
            AssertCookedModel(transform, mesh, entity, Path.Combine(fixtureRoot, "model-validation", platformId), typeof(MeshComponent),
                nameof(MeshComponent.Model), platformId == "dc" ? 64 : 112, platformId == "dc" ? 128 : 216, platformId == "dc", platformId == "dc");
            SceneEntityAsset cpuEntity = Flatten(scene.RootEntities).Single(candidate => candidate.Name == "CpuArrowIntegrityControl");
            SceneComponentAssetRecord cpu = cpuEntity.Components.Single(record => record.ComponentTypeId.Contains(nameof(DemoDisc.Raytracing.SoftwareModelComponent), StringComparison.Ordinal));
            AssertCookedModel(transform, cpu, cpuEntity, Path.Combine(fixtureRoot, "model-validation", platformId),
                typeof(DemoDisc.Raytracing.SoftwareModelComponent), "ModelReference", 112, 216);
            Assert.Equal(original, File.ReadAllBytes(source));
        }

        static void AssertSphereVariants(SceneAsset scene, EditorPlatformBuildScenePackager packager, string fixtureRoot, string platformId) {
            object transform = typeof(EditorPlatformBuildScenePackager).GetField("TransformService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(packager);
            SceneEntityAsset sphereEntity = Flatten(scene.RootEntities).First(entity => entity.Name is
                "DirectionalShadowPlazaHeroSphere" or "PbrMaterialGallerySphere00" or "PbrShadowTheaterSphereLowRoughMetal");
            SceneComponentAssetRecord mesh = sphereEntity.Components.Single(record => record.ComponentTypeId == "helengine.MeshComponent");
            string output = Path.Combine(fixtureRoot, "model-validation", platformId);
            AssertCookedModel(transform, mesh, sphereEntity, output, typeof(MeshComponent), nameof(MeshComponent.Model), platformId == "dc" ? 64 : platformId == "ps1" ? 15 : 325, platformId == "dc" ? 80 : platformId == "ps1" ? 8 : 576, platformId is "dc" or "ps1");
            if (platformId == "ps1") {
                using ModelAsset reduced = ReadCookedModel(transform, mesh, sphereEntity, output, typeof(MeshComponent), nameof(MeshComponent.Model));
                Assert.Equal(reduced.Positions.Length, reduced.Normals.Length);
                Assert.Equal(reduced.Positions.Length, reduced.TexCoords.Length);
                foreach (float3 position in reduced.Positions) {
                    Assert.InRange((double)position.X, -0.500001, 0.500001);
                    Assert.InRange((double)position.Y, -0.500001, 0.500001);
                    Assert.InRange((double)position.Z, -0.500001, 0.500001);
                    double length = Math.Sqrt((double)(position.X * position.X + position.Y * position.Y + position.Z * position.Z));
                    Assert.InRange(length, 0.499999, 0.500001);
                }
                foreach (float3 normal in reduced.Normals) {
                    double length = Math.Sqrt((double)(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z));
                    Assert.InRange(length, 0.999999, 1.000001);
                }
                foreach (float2 uv in reduced.TexCoords) {
                    Assert.InRange((double)uv.X, 0d, 1d);
                    Assert.InRange((double)uv.Y, 0d, 1d);
                }
                Assert.Equal(-0.5d, reduced.Positions.Min(value => (double)value.X), 6);
                Assert.Equal(0.5d, reduced.Positions.Max(value => (double)value.X), 6);
                Assert.Equal(-0.5d, reduced.Positions.Min(value => (double)value.Y), 6);
                Assert.Equal(0.5d, reduced.Positions.Max(value => (double)value.Y), 6);
                Assert.Equal(-0.5d, reduced.Positions.Min(value => (double)value.Z), 6);
                Assert.Equal(0.5d, reduced.Positions.Max(value => (double)value.Z), 6);
                SceneEntityAsset[] sphereConsumers = Flatten(scene.RootEntities).Where(entity =>
                    entity.Name == "DirectionalShadowPlazaHeroSphere" ||
                    entity.Name.StartsWith("PbrMaterialGallerySphere", StringComparison.Ordinal) ||
                    entity.Name.StartsWith("PbrShadowTheaterSphere", StringComparison.Ordinal)).ToArray();
                Assert.Equal(sphereEntity.Name == "PbrMaterialGallerySphere00" ? 25 : sphereEntity.Name == "DirectionalShadowPlazaHeroSphere" ? 1 : 3, sphereConsumers.Length);
                foreach (SceneEntityAsset consumer in sphereConsumers) {
                    SceneComponentAssetRecord consumerMesh = consumer.Components.Single(record => record.ComponentTypeId == "helengine.MeshComponent");
                    AssertCookedModel(transform, consumerMesh, consumer, output, typeof(MeshComponent), nameof(MeshComponent.Model), 15, 8, true);
                }
            }
            SceneEntityAsset cpuEntity = Flatten(scene.RootEntities).Single(entity => entity.Name == "CpuSphereIntegrityControl");
            SceneComponentAssetRecord cpu = cpuEntity.Components
                .Single(record => record.ComponentTypeId.Contains(nameof(DemoDisc.Raytracing.SoftwareModelComponent), StringComparison.Ordinal));
            string source = Path.Combine(fixtureRoot, "assets", SoftwareRayTracingMeshFactory.SpherePath);
            byte[] before = File.ReadAllBytes(source);
            AssertCookedModel(transform, cpu, cpuEntity, output, typeof(DemoDisc.Raytracing.SoftwareModelComponent), "ModelReference", 482, 960);
            Assert.Equal(before, File.ReadAllBytes(source));
            if (platformId == "dc") {
                EntityComponentPlatformOverrideState dc = new ComponentPlatformOverridePayloadService().ReadOverrideStates(mesh)
                    .Single(state => state.Scope.TryGetStepId(SceneOverrideScopeStepKind.Platform, out string id) && id == "dc");
                Assert.True(dc.TryGetMemberValue("MeshModifier0Kind", out string kind));
                Assert.Equal(MeshComponentModifier.TessellateKind, kind);
                Assert.True(dc.TryGetMemberValue("MeshModifier0AtCookTime", out string atCookTime));
                Assert.Equal("False", atCookTime);
                Assert.True(dc.TryGetMemberValue("MeshModifier1Kind", out string reduction));
                Assert.Equal(MeshComponentModifier.ReduceKind, reduction);
            }
        }

        static void AssertCookedModel(object transform, SceneComponentAssetRecord source, SceneEntityAsset entity, string output, Type componentType, string memberName, int vertices, int triangles, bool vertexCap = false, bool triangleCap = false) {
            using ModelAsset model = ReadCookedModel(transform, source, entity, output, componentType, memberName);
            if (vertexCap) Assert.InRange(model.Positions.Length, 3, vertices);
            else Assert.Equal(vertices, model.Positions.Length);
            int triangleCount = (model.Indices16?.Length > 0 ? model.Indices16.Length : model.Indices32.Length) / 3;
            if (triangleCap) Assert.InRange(triangleCount, 1, triangles);
            else Assert.Equal(triangles, triangleCount);
        }

        /// <summary>Cooks one actual consumer reference and returns its geometry for contract assertions.</summary>
        static ModelAsset ReadCookedModel(object transform, SceneComponentAssetRecord source, SceneEntityAsset entity, string output, Type componentType, string memberName) {
            SceneComponentPackagingTransformContext context = new SceneComponentPackagingTransformContext(float3.One, float3.Zero, float4.Identity,
                entity.HasOverrideLevelOrder ? entity.OverrideLevelOrder : null);
            object[] arguments = { source, output, context, null };
            MethodInfo rewrite = transform.GetType().GetMethod("TryTransform", new[] { typeof(SceneComponentAssetRecord), typeof(string), typeof(SceneComponentPackagingTransformContext), typeof(SceneComponentAssetRecord).MakeByRefType() });
            Assert.True((bool)rewrite.Invoke(transform, arguments));
            SceneComponentAssetRecord cooked = Assert.IsType<SceneComponentAssetRecord>(arguments[3]);
            SceneAssetReference modelReference = ReadRuntimeModelReference(cooked, componentType, memberName);
            string path = Path.Combine(output, modelReference.RelativePath.TrimStart('/', '\\'));
            using FileStream stream = File.OpenRead(path);
            return Assert.IsType<ModelAsset>(global::helengine.AssetSerializer.Deserialize(stream));
        }

        static SceneAssetReference ReadRuntimeModelReference(SceneComponentAssetRecord record, Type componentType, string memberName) {
            ScriptComponentReflectionSchema schema = new ScriptComponentReflectionSchemaBuilder().Build(componentType);
            Component component = (Component)Activator.CreateInstance(componentType);
            using MemoryStream stream = new MemoryStream(record.Payload, false);
            using EngineBinaryReader reader = EngineBinaryReader.Create(stream, EngineBinaryEndianness.LittleEndian);
            Assert.Equal(AutomaticScriptComponentRuntimeDeserializer.CurrentVersion, reader.ReadByte());
            reader.NumericPolicy = RealBinaryCodec.ReadAndValidatePolicy(reader, RealRepresentation.Policy);
            Assert.Equal(schema.Members.Count, reader.ReadInt32());
            foreach (ScriptComponentReflectionMember member in schema.Members) {
                if (AutomaticComponentAssetReferenceSupport.IsSupportedAssetReferenceType(member.ValueType) || member.ValueType == typeof(SceneAssetReference)) {
                    SceneAssetReference reference = global::helengine.SceneAssetReferenceFactory.ReadOptionalReference(reader);
                    if (member.Name == memberName) return Assert.IsType<SceneAssetReference>(reference);
                } else if (AutomaticComponentAssetReferenceSupport.IsSupportedAssetReferenceArrayType(member.ValueType)) {
                    int count = reader.ReadInt32();
                    for (int index = 0; index < count; index++) global::helengine.SceneAssetReferenceFactory.ReadOptionalReference(reader);
                } else {
                    MethodInfo readValue = typeof(AutomaticScriptComponentPersistenceDescriptor).GetMethod("ReadSupportedMemberValue", BindingFlags.Static | BindingFlags.NonPublic);
                    object value = readValue.Invoke(null, new object[] { reader, member, component, new EntitySaveComponent(), null });
                    member.SetValue(component, value);
                }
            }
            throw new InvalidOperationException("Missing runtime model reference " + memberName);
        }

        /// <summary>Uses the actual cook resolver to check scalar and array entity references in each pruned clone.</summary>
        static void AssertReferencesResolve(SceneAsset scene, EditorPlatformBuildScenePackager packager, string fixtureRoot, string platformId, string sceneId) {
            object transform = typeof(EditorPlatformBuildScenePackager).GetField("TransformService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(packager);
            MethodInfo effectiveRecord = transform.GetType().GetMethod("ResolveTargetPlatformComponentRecord", BindingFlags.Instance | BindingFlags.NonPublic);
            EditorOverrideScopeResolver resolver = EditorOverrideScopeResolver.Load(fixtureRoot);
            ComponentPersistenceRegistry registry = new ComponentPersistenceRegistry();
            SceneEntityAsset[] entities = Flatten(scene.RootEntities).ToArray();
            HashSet<uint> ids = entities.Select(entity => entity.Id).ToHashSet();
            Assert.Equal(entities.Length, ids.Count);
            List<string> missing = new List<string>();
            int referenceCount = 0;
            foreach (SceneEntityAsset entity in entities) {
                EditorOverrideScope target = resolver.BuildTargetPath(entity.OverrideLevelOrder ?? EditorOverrideLevelOrder.Default, platformId, "debug");
                foreach (SceneComponentAssetRecord persisted in entity.Components ?? Array.Empty<SceneComponentAssetRecord>()) {
                    SceneComponentAssetRecord record = (SceneComponentAssetRecord)effectiveRecord.Invoke(transform, new object[] { persisted, target, null });
                    Component component = registry.GetDescriptor(record.ComponentTypeId).DeserializeComponent(record, new EntitySaveComponent(), null);
                    foreach (PropertyInfo property in component.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)) {
                        IEnumerable<SceneEntityReference> references = property.PropertyType == typeof(SceneEntityReference)
                            ? new[] { (SceneEntityReference)property.GetValue(component) }
                            : property.PropertyType == typeof(SceneEntityReference[]) ? (SceneEntityReference[])property.GetValue(component) : Array.Empty<SceneEntityReference>();
                        foreach (SceneEntityReference reference in references ?? Array.Empty<SceneEntityReference>()) {
                            if (reference == null || reference.EntityId == 0) continue;
                            referenceCount++;
                            if (!ids.Contains(reference.EntityId)) missing.Add(entity.Name + "/" + component.GetType().Name + "." + property.Name + " -> " + reference.EntityId);
                        }
                    }
                }
            }
            Assert.True(referenceCount > 0, sceneId + " must exercise actual authored entity references.");
            Assert.True(missing.Count == 0, sceneId + "/" + platformId + ": " + string.Join("; ", missing));
        }

        /// <summary>Supplies inexpensive mesh dependencies to the unchanged production factories.</summary>
        static GeneratedAuthoringSceneDefinition CreateDefinition(string sceneId, IEditorProjectAuthoringSession session, EditorAuthoringTransaction transaction, FontAsset font, RuntimeModel generatedSphere = null, RuntimeModel generatedCube = null, RuntimeModel generatedPlane = null) {
            string project = DemoDiscTestProject.RootPath;
            RuntimeModel model = generatedCube ?? new RenderingTestRuntimeModel();
            RuntimeModel plane = generatedPlane ?? model;
            RuntimeMaterial material = new RuntimeMaterial();
            RuntimeMaterial[] grid = Enumerable.Range(0, 16).Select(_ => material).ToArray();
            RuntimeMaterial[] gallery = Enumerable.Range(0, 25).Select(_ => material).ToArray();
            switch (sceneId) {
                case "cube_test": return new CubeTestSceneFactory(session, transaction).CreateSceneDefinition(project, model, material);
                case "colored_cube_grid": return new ColoredCubeGridSceneFactory(session, transaction).CreateSceneDefinition(project, model, grid);
                case "textured_cube_grid": return new TexturedCubeGridSceneFactory(session, transaction).CreateSceneDefinition(project, model, grid);
                case "axis_test": return new AxisTestSceneFactory(session, transaction).CreateSceneDefinition(project, model, model, gallery.Take(5).ToArray());
                case "axis_test2": return new AxisTest2SceneFactory(session, transaction).CreateSceneDefinition(project, model, model, gallery.Take(5).ToArray());
                case "test_scene_matrix_render": return new MatrixRenderSceneFactory(session, transaction).CreateSceneDefinition(project, model);
                case "directional_shadow_plaza": return new DirectionalShadowPlazaSceneFactory(session, transaction).CreateSceneDefinition(project, plane, model, generatedSphere ?? model, material);
                case "pbr_material_gallery": return new PbrMaterialGallerySceneFactory(session, transaction).CreateSceneDefinition(project, plane, generatedSphere ?? model, material, gallery);
                case "pbr_textured_showcase": return new PbrTexturedShowcaseSceneFactory(session, transaction).CreateSceneDefinition(project, model, plane, material, material, material);
                case "pbr_shadow_theater": return new PbrShadowTheaterSceneFactory(session, transaction).CreateSceneDefinition(project, model, generatedSphere ?? model, material, gallery);
                default:
                    SoftwarePathTracerSceneFactory tracer = new SoftwarePathTracerSceneFactory(session);
                    return tracer.WithMobilePresentation(sceneId == "software_path_tracer"
                        ? tracer.CreateSceneDefinition(project, EngineSceneAssetReferenceFactory.CreateCubeModel(), font)
                        : tracer.CreateShowcaseDefinition(project, "scenes/rendering/" + sceneId + ".helen", font, EngineSceneAssetReferenceFactory.CreateSphereModel(), EngineSceneAssetReferenceFactory.CreateSphereModel()));
            }
        }

        /// <summary>Enumerates the saved clone after production pruning.</summary>
        static IEnumerable<SceneEntityAsset> Flatten(IEnumerable<SceneEntityAsset> roots) {
            foreach (SceneEntityAsset entity in roots ?? Array.Empty<SceneEntityAsset>()) {
                yield return entity;
                foreach (SceneEntityAsset child in Flatten(entity.Children)) yield return child;
            }
        }

        /// <summary>Visits mesh dependencies before the production writer owns and disposes the generated roots.</summary>
        static IEnumerable<Entity> FlattenLive(IEnumerable<Entity> roots) {
            foreach (Entity entity in roots ?? Array.Empty<Entity>()) {
                yield return entity;
                foreach (Entity child in FlattenLive(entity.Children)) yield return child;
            }
        }
    }
}
