using System.Globalization;
using System.Text;
using DemoDisc.menu;
using DemoDisc.rendering;
using helengine.editor;

namespace DemoDisc.EditorTools {
    /// <summary>
    /// Builds the live-authored axis-test scene and its generated directional-light arrow model.
    /// </summary>
    public sealed class AxisTestSceneFactory {
        /// <summary>
        /// Host-owned capability used to resolve generated control icons and fonts.
        /// </summary>
        readonly IEditorProjectAuthoringSession AssetAuthoringService;
        readonly EditorAuthoringTransaction Transaction;
        /// <summary>
        /// Stable scene id used by the generated axis-test showcase.
        /// </summary>
        public const string SceneId = RenderingSceneGenerator.AxisTestSceneId;

        /// <summary>
        /// Layer mask used by authored scene objects in packaged runtime scenes.
        /// </summary>
        const ushort SceneObjectsLayerMask = 0b0100000000000000;

        /// <summary>
        /// Stable save-state slot name used for serialized mesh model references.
        /// </summary>
        const string MeshModelReferenceName = "Model";

        /// <summary>
        /// Stable save-state slot name used for serialized mesh material references.
        /// </summary>
        const string MeshMaterialReferenceName = "Materials[0]";

        /// <summary>
        /// Stable project-relative path to the imported directional-light arrow model source.
        /// </summary>
        const string ArrowModelRelativePath = "models/rendering/axis_test/directional_light_arrow.obj";

        /// <summary>Native render-only Dreamcast variant; the common imported OBJ remains unchanged.</summary>
        public const string DreamcastArrowModelRelativePath = "models/rendering/axis_test/directional_light_arrow.dc.hasset";

        /// <summary>
        /// Stable project-relative path to the marker material settings used by the directional-light arrow.
        /// </summary>
        const string MarkerMaterialRelativePath = "materials/rendering/axis_test/Marker.hasset";

        /// <summary>
        /// Stable material paths used by the axis-test scene.
        /// </summary>
        static readonly string[] AxisMaterialRelativePaths = {
            "materials/rendering/axis_test/X.hasset",
            "materials/rendering/axis_test/Y.hasset",
            "materials/rendering/axis_test/Z.hasset",
            "materials/rendering/axis_test/Ground.hasset",
            "materials/rendering/axis_test/Marker.hasset"
        };

        /// <summary>
        /// World-space position used to keep the directional-light arrow centered in the authored camera view.
        /// </summary>
        static readonly float3 ArrowRigLocalPosition = new float3(5f, 6f, 0f);

        /// <summary>
        /// Radius of the generated directional-light arrow shaft.
        /// </summary>
        const float ArrowShaftRadius = 0.05f;

        /// <summary>
        /// Length of the generated directional-light arrow shaft.
        /// </summary>
        const float ArrowShaftLength = 0.58f;

        /// <summary>
        /// Radius of the generated directional-light arrow head.
        /// </summary>
        const float ArrowHeadRadius = 0.18f;

        /// <summary>
        /// Length of the generated directional-light arrow head.
        /// </summary>
        const float ArrowHeadLength = 0.28f;

        /// <summary>
        /// Segment count used for the generated directional-light arrow round details.
        /// </summary>
        const int ArrowRoundSegments = 18;

        /// <summary>
        /// Uniform scale applied to the generated directional-light arrow so it remains readable from the authored camera.
        /// </summary>
        const float ArrowVisualScale = 8f;

        /// <summary>
        /// Angular speed applied to the directional-light arrow sweep in radians per second.
        /// </summary>
        const float ArrowAngularSpeedRadians = (float)(-Math.PI / 8.0);

        /// <summary>
        /// Initializes one axis-test scene factory.
        /// </summary>
        /// <param name="assetAuthoringService">Host-owned capability used by the shared instruction overlay.</param>
        public AxisTestSceneFactory(IEditorProjectAuthoringSession assetAuthoringService, EditorAuthoringTransaction transaction) {
            AssetAuthoringService = assetAuthoringService ?? throw new ArgumentNullException(nameof(assetAuthoringService));
            Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        }

        /// <summary>
        /// Creates the live-authored axis-test scene definition.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative project root path used to resolve generated prompt icons.</param>
        /// <param name="cubeModel">Generated cube runtime model assigned to the authored mesh entities.</param>
        /// <param name="arrowModel">Runtime model used by the directional-light arrow.</param>
        /// <param name="axisMaterials">Loaded runtime materials ordered as X, Y, Z, ground, and marker.</param>
        /// <returns>Live-authored scene definition for the axis-test showcase.</returns>
        public GeneratedAuthoringSceneDefinition CreateSceneDefinition(string projectRootPath, RuntimeModel cubeModel, RuntimeModel arrowModel, RuntimeMaterial[] axisMaterials) {
            if (string.IsNullOrWhiteSpace(projectRootPath)) {
                throw new ArgumentException("Project root path must be provided.", nameof(projectRootPath));
            } else if (cubeModel == null) {
                throw new ArgumentNullException(nameof(cubeModel));
            } else if (arrowModel == null) {
                throw new ArgumentNullException(nameof(arrowModel));
            } else if (axisMaterials == null) {
                throw new ArgumentNullException(nameof(axisMaterials));
            } else if (axisMaterials.Length != AxisMaterialRelativePaths.Length) {
                throw new ArgumentException("Axis-test generation requires five runtime materials.", nameof(axisMaterials));
            }

            FontAsset instructionFont = ResolveRequiredEditorFont();
            DemoSceneInstructionOverlayFactory instructionOverlayFactory = new DemoSceneInstructionOverlayFactory(AssetAuthoringService, Transaction);
            Entity cameraEntity = CreateCameraEntity();
            Entity instructionOverlayEntity = instructionOverlayFactory.CreateDesktopInstructionOverlayRoot(projectRootPath, instructionFont);
            ConsoleCameraLightInstructionsSceneAttachmentService consoleInstructionAttachmentService = new ConsoleCameraLightInstructionsSceneAttachmentService();
            Entity consoleInstructionBlueprintEntity = consoleInstructionAttachmentService.CreateBlueprintInstanceRoot(projectRootPath, AssetAuthoringService);
            Entity directionalLightRig = CreateDirectionalLightRigEntity(projectRootPath, arrowModel, axisMaterials[4]);
            Entity directionalLight = directionalLightRig.Children[0];

            GeneratedAuthoringSceneDefinition sceneDefinition = new GeneratedAuthoringSceneDefinition {
                SceneId = SceneId,
                SceneSettings = new SceneSettingsAsset(),
                NintendoDsScene = new GeneratedDsSceneDefinition {
                    BottomScreenRootEntities = [.. instructionOverlayFactory.CreateNintendoDsBottomInstructionRoots(instructionFont), CreateHandheldUiEntity()]
                },
                RootEntities = new[] {
                    cameraEntity,
                    directionalLightRig,
                    CreateFloorEntity(cubeModel, axisMaterials[3]),
                    CreateGroundEntity(cubeModel, axisMaterials[3]),
                    CreateXAxisEntity(cubeModel, axisMaterials[0]),
                    CreateYAxisEntity(cubeModel, axisMaterials[1]),
                    CreateZAxisEntity(cubeModel, axisMaterials[2]),
                    CreateOriginMarkerEntity(cubeModel, axisMaterials[4]),
                    CreateXAxisMarkerEntity(cubeModel, axisMaterials[4]),
                    CreateYAxisMarkerEntity(cubeModel, axisMaterials[4]),
                    CreateZAxisMarkerEntity(cubeModel, axisMaterials[4])
                },
                DesktopPresentationRootEntities = new[] {
                    instructionOverlayEntity,
                    consoleInstructionBlueprintEntity,
                    CreateUiEntity(directionalLight)
                }
            };
            new MobilePresentationAuthoringService().ConfigureScenePresentation(sceneDefinition.DesktopPresentationRootEntities);
            return sceneDefinition;
        }

        /// <summary>
        /// Creates the generated directional-light arrow runtime model used by the live-authored axis-test scene.
        /// </summary>
        /// <returns>Runtime directional-light arrow model.</returns>
        public RuntimeModel CreateArrowRuntimeModel() {
            return AssetAuthoringService.OwningCore.RenderManager3D.BuildModelFromRaw(CreateArrowModelAsset());
        }

        /// <summary>Uses the common cylinder/cone authoring path with six radial segments for the Dreamcast GPU budget.</summary>
        /// <returns>Identity-bearing native model with complete geometry attributes and measured bounds.</returns>
        public ModelAsset CreateDreamcastArrowModelAsset() {
            ModelAsset asset = CreateArrowModelAsset(6);
            asset.Id = "Models.rendering.axis_test.directional_light_arrow.dc";
            asset.AuthoringAssetId = ProjectAuthoringAssetIdentityCatalog.GetNativeAssetIdentity(DreamcastArrowModelRelativePath);
            asset.FormerAuthoringAssetIds = Array.Empty<string>();
            asset.BoundsMin = new float3(asset.Positions.Min(position => position.X), asset.Positions.Min(position => position.Y), asset.Positions.Min(position => position.Z));
            asset.BoundsMax = new float3(asset.Positions.Max(position => position.X), asset.Positions.Max(position => position.Y), asset.Positions.Max(position => position.Z));
            return asset;
        }

        /// <summary>Resolves the static scales shared by both Axis scenes before PS1 render-only baking.</summary>
        /// <param name="modelName">One of the six explicitly authored axis geometry roles.</param>
        /// <returns>The common authored entity scale, without changing other platform transforms.</returns>
        public static float3 GetPlayStationAxisModelScale(string modelName) {
            return modelName switch {
                "arrow" => new float3(8f, 8f, 8f),
                "floor" => new float3(14f, 0.5f, 14f),
                "ground" => new float3(14f, 14f, 0.5f),
                "x_axis" => new float3(10f, 0.5f, 0.5f),
                "y_axis" => new float3(0.5f, 10f, 0.5f),
                "z_axis" => new float3(0.5f, 0.5f, 10f),
                _ => throw new ArgumentException("Unknown PS1 axis model role.", nameof(modelName))
            };
        }

        /// <summary>Builds a native render-only variant so the PS1 GTE receives a unit-scale entity matrix.</summary>
        /// <param name="modelName">Explicit geometry role whose native path and identity are registered in the catalog.</param>
        /// <returns>Original topology with static scale baked into positions and inverse-transpose normals.</returns>
        public ModelAsset CreatePlayStationAxisModelAsset(string modelName) {
            float3 scale = GetPlayStationAxisModelScale(modelName);
            ModelAsset asset = modelName == "arrow" ? CreateArrowModelAsset() : ModelUtils.GenerateCubeMesh(float3.Zero, float3.One);
            asset.Id = "Models.rendering.axis_test.ps1." + modelName;
            asset.AuthoringAssetId = ProjectAuthoringAssetIdentityCatalog.GetNativeAssetIdentity("models/rendering/axis_test/ps1/" + modelName + ".hasset");
            asset.FormerAuthoringAssetIds = Array.Empty<string>();
            ModelTessellationProcessor.ApplyBakeScale(asset, scale);
            asset.BoundsMin = new float3(asset.Positions.Min(position => position.X), asset.Positions.Min(position => position.Y), asset.Positions.Min(position => position.Z));
            asset.BoundsMax = new float3(asset.Positions.Max(position => position.X), asset.Positions.Max(position => position.Y), asset.Positions.Max(position => position.Z));
            return asset;
        }

        /// <summary>
        /// Creates the authored camera entity for the live axis-test scene.
        /// </summary>
        /// <returns>Live authored camera entity.</returns>
        Entity CreateCameraEntity() {
            Entity entity = AssetAuthoringService.OwningCore.EntityFactory.Create("AxisTestCamera");
            entity.LocalPosition = new float3(5f, 6f, 30f);
            entity.LocalScale = float3.One;
            entity.LocalOrientation = float4.Identity;
            entity.AddComponent(new CameraComponent {
                CameraDrawOrder = 0,
                LayerMask = SceneObjectsLayerMask,
                Viewport = new float4(0f, 0f, 1f, 1f),
                NearPlaneDistance = 0.1f,
                FarPlaneDistance = 64f,
                ClearSettings = new CameraClearSettings(
                    true,
                    new float4(100f / 255f, 149f / 255f, 237f / 255f, 1f),
                    true,
                    1f,
                    false,
                    0),
                RenderSettings = new CameraRenderSettings {
                    DepthPrepassMode = DepthPrepassMode.Auto,
                    ShadowDistance = 32f,
                    PostProcessTier = PostProcessTier.Disabled
                }
            });
            entity.AddComponent(new DemoDisc.rendering.DemoDiscOrbitCameraComponent {
                OrbitCenter = float3.Zero,
                AutoYawSpeedRadians = 0.08f
            });
            return entity;
        }

        /// <summary>
        /// Creates the authored UI root entity for the live axis-test scene.
        /// </summary>
        /// <returns>Live authored UI entity.</returns>
        Entity CreateUiEntity(Entity directionalLight) {
            return new DemoDiscSceneUiKitFactory(AssetAuthoringService).CreateStandardSceneUi("AxisTestUi", "4. Axis 1", new[] { directionalLight });
        }

        /// <summary>
        /// Creates the bottom-screen UI root shown on the dual-screen rigs.
        /// </summary>
        /// <returns>Live authored bottom-screen UI root entity.</returns>
        Entity CreateHandheldUiEntity() {
            return new DemoDiscSceneUiKitFactory(AssetAuthoringService).CreateHandheldSceneUi("AxisTestUi", "4. Axis 1");
        }

        /// <summary>
        /// Creates the authored directional-light rig entity for the live axis-test scene.
        /// </summary>
        /// <param name="arrowModel">Runtime model used by the directional-light arrow.</param>
        /// <param name="markerMaterial">Runtime marker material used by the directional-light arrow.</param>
        /// <returns>Live authored directional-light rig entity.</returns>
        Entity CreateDirectionalLightRigEntity(string projectRootPath, RuntimeModel arrowModel, RuntimeMaterial markerMaterial) {
            if (arrowModel == null) {
                throw new ArgumentNullException(nameof(arrowModel));
            } else if (markerMaterial == null) {
                throw new ArgumentNullException(nameof(markerMaterial));
            }

            Entity entity = AssetAuthoringService.OwningCore.EntityFactory.Create("AxisTestSunRig");
            entity.LayerMask = SceneObjectsLayerMask;
            entity.LocalPosition = ArrowRigLocalPosition;
            entity.LocalScale = float3.One;
            entity.LocalOrientation = CreateArrowFacingUpOrientation();
            entity.AddChild(CreateDirectionalLightArrowEntity(projectRootPath, arrowModel, markerMaterial));
            return entity;
        }

        /// <summary>
        /// Creates the authored directional-light arrow entity for the live axis-test scene.
        /// </summary>
        /// <param name="arrowModel">Runtime model used by the arrow mesh.</param>
        /// <param name="markerMaterial">Runtime marker material used by the arrow mesh.</param>
        /// <returns>Live authored directional-light arrow entity.</returns>
        Entity CreateDirectionalLightArrowEntity(string projectRootPath, RuntimeModel arrowModel, RuntimeMaterial markerMaterial) {
            if (arrowModel == null) {
                throw new ArgumentNullException(nameof(arrowModel));
            } else if (markerMaterial == null) {
                throw new ArgumentNullException(nameof(markerMaterial));
            }

            Entity entity = AssetAuthoringService.OwningCore.EntityFactory.Create("AxisTestSunArrow");
            entity.LayerMask = SceneObjectsLayerMask;
            entity.LocalPosition = float3.Zero;
            entity.LocalScale = new float3(ArrowVisualScale, ArrowVisualScale, ArrowVisualScale);
            entity.LocalOrientation = float4.Identity;
            entity.AddComponent(new MeshComponent {
                Model = arrowModel,
                Materials = new[] { markerMaterial },
                RenderOrder3D = 0
            });
            ApplyArrowMeshAssetReferences(projectRootPath, entity);
            entity.AddComponent(new DirectionalLightComponent {
                Color = new float4(1f, 1f, 1f, 1f),
                Intensity = 1.2f,
                ShadowsEnabled = true,
                ShadowMapMode = ShadowMapMode.Forced,
                ShadowStrength = 1f,
                ShadowDistance = 32f
            });
            entity.AddComponent(new DemoDisc.rendering.AxisRotationComponent {
                Axis = new float3(1f, 0f, 0f),
                AngularSpeedRadiansPerSecond = ArrowAngularSpeedRadians
            });
            return entity;
        }

        /// <summary>
        /// Stores the stable imported arrow-model and marker-material references required by scene serialization.
        /// </summary>
        /// <param name="entity">Arrow entity that owns the generated mesh component.</param>
        void ApplyArrowMeshAssetReferences(string projectRootPath, Entity entity) {
            if (entity == null) {
                throw new ArgumentNullException(nameof(entity));
            }

            MeshComponent meshComponent = FindRequiredComponent<MeshComponent>(entity);
            EntitySaveComponent saveComponent = FindRequiredEntitySaveComponent(entity);
            saveComponent.SetAssetReference(meshComponent, MeshModelReferenceName, AssetAuthoringService.CreateFileReference(ArrowModelRelativePath, AssetEntryKind.Model));
            saveComponent.SetAssetReference(meshComponent, MeshMaterialReferenceName, AssetAuthoringService.CreateFileReference(MarkerMaterialRelativePath, AssetEntryKind.Material));
        }

        /// <summary>
        /// Creates the authored X-axis mesh entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime X-axis material.</param>
        /// <returns>Live authored X-axis entity.</returns>
        Entity CreateXAxisEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestXAxis", new float3(5f, 0f, 0f), new float3(10f, 0.5f, 0.5f), model, material);
        }

        /// <summary>
        /// Creates the authored Y-axis mesh entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime Y-axis material.</param>
        /// <returns>Live authored Y-axis entity.</returns>
        Entity CreateYAxisEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestYAxis", new float3(0f, 5f, 0f), new float3(0.5f, 10f, 0.5f), model, material);
        }

        /// <summary>
        /// Creates the authored Z-axis mesh entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime Z-axis material.</param>
        /// <returns>Live authored Z-axis entity.</returns>
        Entity CreateZAxisEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestZAxis", new float3(0f, 0f, 5f), new float3(0.5f, 0.5f, 10f), model, material);
        }

        /// <summary>
        /// Creates the authored floor entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime ground material.</param>
        /// <returns>Live authored floor entity.</returns>
        Entity CreateFloorEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestFloor", new float3(5f, -5f, 5f), new float3(14f, 0.5f, 14f), model, material);
        }

        /// <summary>
        /// Creates the authored ground entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime ground material.</param>
        /// <returns>Live authored ground entity.</returns>
        Entity CreateGroundEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestGround", new float3(5f, 5f, -5f), new float3(14f, 14f, 0.5f), model, material);
        }

        /// <summary>
        /// Creates the authored origin marker entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime marker material.</param>
        /// <returns>Live authored origin marker entity.</returns>
        Entity CreateOriginMarkerEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestOriginMarker", float3.Zero, new float3(0.5f, 0.5f, 0.5f), model, material);
        }

        /// <summary>
        /// Creates the authored X-axis marker entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime marker material.</param>
        /// <returns>Live authored X-axis marker entity.</returns>
        Entity CreateXAxisMarkerEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestXAxisMarker", new float3(5f, 0f, 0f), new float3(0.35f, 0.35f, 0.35f), model, material);
        }

        /// <summary>
        /// Creates the authored Y-axis marker entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime marker material.</param>
        /// <returns>Live authored Y-axis marker entity.</returns>
        Entity CreateYAxisMarkerEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestYAxisMarker", new float3(0f, 5f, 0f), new float3(0.35f, 0.35f, 0.35f), model, material);
        }

        /// <summary>
        /// Creates the authored Z-axis marker entity for the live axis-test scene.
        /// </summary>
        /// <param name="model">Generated cube runtime model used by the mesh.</param>
        /// <param name="material">Runtime marker material.</param>
        /// <returns>Live authored Z-axis marker entity.</returns>
        Entity CreateZAxisMarkerEntity(RuntimeModel model, RuntimeMaterial material) {
            return CreateAxisEntity("AxisTestZAxisMarker", new float3(0f, 0f, 5f), new float3(0.35f, 0.35f, 0.35f), model, material);
        }

        /// <summary>
        /// Creates one shared mesh entity for the axis-test showcase.
        /// </summary>
        /// <param name="name">Stable entity name.</param>
        /// <param name="localPosition">Local position assigned to the entity.</param>
        /// <param name="localScale">Local scale assigned to the entity.</param>
        /// <param name="model">Runtime model assigned to the mesh.</param>
        /// <param name="material">Runtime material assigned to the mesh.</param>
        /// <returns>Live authored mesh entity.</returns>
        Entity CreateAxisEntity(string name, float3 localPosition, float3 localScale, RuntimeModel model, RuntimeMaterial material) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new ArgumentException("Entity name must be provided.", nameof(name));
            } else if (model == null) {
                throw new ArgumentNullException(nameof(model));
            } else if (material == null) {
                throw new ArgumentNullException(nameof(material));
            }

            Entity entity = AssetAuthoringService.OwningCore.EntityFactory.Create(name);
            entity.LayerMask = SceneObjectsLayerMask;
            entity.LocalPosition = localPosition;
            entity.LocalScale = localScale;
            entity.LocalOrientation = float4.Identity;
            entity.AddComponent(new MeshComponent {
                Model = model,
                Materials = new[] { material },
                RenderOrder3D = 0
            });
            return entity;
        }

        /// <summary>
        /// Builds one combined model asset that matches the editor directional-light icon orientation.
        /// </summary>
        /// <param name="roundSegments">Radial segments shared by the shaft and head; defaults to the existing common geometry.</param>
        /// <returns>Combined directional-light arrow model asset.</returns>
        ModelAsset CreateArrowModelAsset(int roundSegments = ArrowRoundSegments) {
            List<float3> positions = new List<float3>();
            List<float3> normals = new List<float3>();
            List<float2> texCoords = new List<float2>();
            List<ushort> indices = new List<ushort>();

            float4 forwardOrientation = CreateNegativeZAxisOrientation();
            AppendModelAsset(
                positions,
                normals,
                texCoords,
                indices,
                TransformGizmoMeshFactory.CreateCylinder(ArrowShaftRadius, ArrowShaftLength, roundSegments),
                forwardOrientation,
                float3.Zero);
            AppendModelAsset(
                positions,
                normals,
                texCoords,
                indices,
                TransformGizmoMeshFactory.CreateCone(ArrowHeadRadius, ArrowHeadLength, roundSegments),
                forwardOrientation,
                new float3(0f, 0f, -ArrowShaftLength));

            return new ModelAsset {
                Id = "Models.rendering.axis_test.directional_light_arrow",
                Positions = positions.ToArray(),
                Normals = normals.ToArray(),
                TexCoords = texCoords.ToArray(),
                Indices16 = indices.ToArray()
            };
        }

        /// <summary>
        /// Appends one source model asset into the supplied combined directional-light arrow mesh.
        /// </summary>
        /// <param name="positions">Destination position stream.</param>
        /// <param name="normals">Destination normal stream.</param>
        /// <param name="texCoords">Destination texture-coordinate stream.</param>
        /// <param name="indices">Destination 16-bit triangle-index stream.</param>
        /// <param name="source">Source model asset to append.</param>
        /// <param name="orientation">Orientation applied to positions and normals.</param>
        /// <param name="translation">Translation applied after rotation.</param>
        void AppendModelAsset(
            List<float3> positions,
            List<float3> normals,
            List<float2> texCoords,
            List<ushort> indices,
            ModelAsset source,
            float4 orientation,
            float3 translation) {
            if (positions == null) {
                throw new ArgumentNullException(nameof(positions));
            } else if (normals == null) {
                throw new ArgumentNullException(nameof(normals));
            } else if (texCoords == null) {
                throw new ArgumentNullException(nameof(texCoords));
            } else if (indices == null) {
                throw new ArgumentNullException(nameof(indices));
            } else if (source == null) {
                throw new ArgumentNullException(nameof(source));
            } else if (source.Positions == null || source.Normals == null || source.TexCoords == null || source.Indices16 == null) {
                throw new InvalidOperationException("Directional-light arrow generation requires complete 16-bit mesh data.");
            }

            int vertexOffset = positions.Count;
            if (vertexOffset > ushort.MaxValue) {
                throw new InvalidOperationException("Directional-light arrow vertex count exceeds 16-bit index capacity.");
            }

            for (int vertexIndex = 0; vertexIndex < source.Positions.Length; vertexIndex++) {
                positions.Add(float4.RotateVector(source.Positions[vertexIndex], orientation) + translation);
                normals.Add(float4.RotateVector(source.Normals[vertexIndex], orientation));
                texCoords.Add(source.TexCoords[vertexIndex]);
            }

            for (int index = 0; index < source.Indices16.Length; index++) {
                int combinedIndex = source.Indices16[index] + vertexOffset;
                if (combinedIndex > ushort.MaxValue) {
                    throw new InvalidOperationException("Directional-light arrow index exceeds 16-bit capacity.");
                }

                indices.Add((ushort)combinedIndex);
            }
        }

        /// <summary>
        /// Creates the fixed child orientation that points the authored light arrow upward in camera space.
        /// </summary>
        /// <returns>Quaternion rotating local -Z into world +Y.</returns>
        float4 CreateArrowFacingUpOrientation() {
            float3 xAxis = new float3(1f, 0f, 0f);
            float4 orientation;
            float4.CreateFromAxisAngle(ref xAxis, (float)(Math.PI * 0.5), out orientation);
            return orientation;
        }

        /// <summary>
        /// Creates the rotation that maps +Y-aligned primitive meshes into the local -Z forward axis.
        /// </summary>
        /// <returns>Quaternion rotating +Y into -Z.</returns>
        float4 CreateNegativeZAxisOrientation() {
            float3 xAxis = new float3(1f, 0f, 0f);
            float4 orientation;
            float4.CreateFromAxisAngle(ref xAxis, (float)(-Math.PI * 0.5), out orientation);
            return orientation;
        }

        /// <summary>
        /// Appends one float to the supplied OBJ builder using invariant formatting.
        /// </summary>
        /// <param name="builder">Destination text builder.</param>
        /// <param name="value">Float value to append.</param>
        void AppendInvariantFloat(StringBuilder builder, float value) {
            if (builder == null) {
                throw new ArgumentNullException(nameof(builder));
            }

            builder.Append(value.ToString("G9", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Appends one OBJ face vertex reference using the shared position, texture-coordinate, and normal index.
        /// </summary>
        /// <param name="builder">Destination text builder.</param>
        /// <param name="zeroBasedIndex">Zero-based mesh vertex index.</param>
        void AppendObjFaceVertex(StringBuilder builder, ushort zeroBasedIndex) {
            if (builder == null) {
                throw new ArgumentNullException(nameof(builder));
            }

            int oneBasedIndex = zeroBasedIndex + 1;
            builder.Append(oneBasedIndex);
            builder.Append('/');
            builder.Append(oneBasedIndex);
            builder.Append('/');
            builder.Append(oneBasedIndex);
        }

        /// <summary>
        /// Resolves the editor font used by the live camera entity.
        /// </summary>
        /// <returns>Loaded default editor font.</returns>
        FontAsset ResolveRequiredEditorFont() {
            if (AssetAuthoringService.RendererResources.DefaultFontAsset == null) {
                throw new InvalidOperationException("A default editor font must be loaded before the scene can be generated.");
            }

            return AssetAuthoringService.RendererResources.DefaultFontAsset;
        }

        /// <summary>
        /// Resolves the hidden entity save component attached by the editor entity factory.
        /// </summary>
        /// <param name="entity">Entity whose save component should be returned.</param>
        /// <returns>Attached entity save component.</returns>
        EntitySaveComponent FindRequiredEntitySaveComponent(Entity entity) {
            if (entity == null) {
                throw new ArgumentNullException(nameof(entity));
            } else if (entity.Components == null) {
                throw new InvalidOperationException("Generated entities must expose initialized component collections.");
            }

            for (int index = 0; index < entity.Components.Count; index++) {
                if (entity.Components[index] is EntitySaveComponent saveComponent) {
                    return saveComponent;
                }
            }

            throw new InvalidOperationException("Generated entities must include EntitySaveComponent.");
        }

        /// <summary>
        /// Resolves one required component from the supplied generated entity.
        /// </summary>
        /// <typeparam name="TComponent">Component type to resolve.</typeparam>
        /// <param name="entity">Entity whose component should be returned.</param>
        /// <returns>Attached component instance.</returns>
        TComponent FindRequiredComponent<TComponent>(Entity entity) where TComponent : Component {
            if (entity == null) {
                throw new ArgumentNullException(nameof(entity));
            } else if (entity.Components == null) {
                throw new InvalidOperationException("Generated entities must expose initialized component collections.");
            }

            for (int index = 0; index < entity.Components.Count; index++) {
                if (entity.Components[index] is TComponent component) {
                    return component;
                }
            }

            throw new InvalidOperationException($"Generated entity is missing required component '{typeof(TComponent).Name}'.");
        }
    }
}
