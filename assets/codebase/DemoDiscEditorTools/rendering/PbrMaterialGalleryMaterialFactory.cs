using helengine;
using DemoDisc.rendering;

namespace DemoDisc.EditorTools {
    /// <summary>
    /// Writes the twenty-five metallic-by-roughness material assets and builds their in-memory runtime materials for the PBR material gallery showcase.
    /// </summary>
    public sealed class PbrMaterialGalleryMaterialFactory {
        /// <summary>
        /// Number of metallic steps swept by the gallery grid, evenly spanning zero to one.
        /// </summary>
        public const int MetallicSteps = 5;

        /// <summary>
        /// Number of roughness steps swept by the gallery grid, evenly spanning zero to one.
        /// </summary>
        public const int RoughnessSteps = 5;

        /// <summary>
        /// Stable Windows and PSP schema identifier used by the standard shader material path.
        /// </summary>
        const string WindowsMaterialSchemaId = "standard-shader";

        /// <summary>Existing PS1 opaque material contract used by the bounded flat-shaded gallery.</summary>
        const string Ps1MaterialSchemaId = "ps1-opaque-v1";

        /// <summary>
        /// Stable PS2 textured material schema identifier.
        /// </summary>
        const string Ps2MaterialSchemaId = "ps2-simple-lit-textured";

        /// <summary>
        /// Stable GameCube untextured material schema identifier.
        /// </summary>
        const string GameCubeMaterialSchemaId = "gamecube-standard";

        /// <summary>
        /// Stable Nintendo DS untextured material schema identifier.
        /// </summary>
        const string DsMaterialSchemaId = "ds-standard-lit";

        /// <summary>
        /// Stable built-in forward shader asset id used by the editor preview material path.
        /// </summary>
        const string StandardShaderAssetId = "ForwardStandardShader";

        /// <summary>
        /// Stable built-in standard shader source file used by generated gallery runtime materials.
        /// </summary>
        const string StandardShaderSourceFileName = "ForwardStandardShader.hlsl";

        /// <summary>
        /// Stable standard shader vertex program used by preview material payloads.
        /// </summary>
        const string StandardVertexProgramName = "ForwardStandardShader.vs";

        /// <summary>
        /// Stable standard shader pixel program used by preview material payloads.
        /// </summary>
        const string StandardPixelProgramName = "ForwardStandardShader.ps";

        /// <summary>
        /// Stable mesh variant used by preview material payloads.
        /// </summary>
        const string StandardMeshVariantName = "Mesh";

        const string UseCustomShaderFieldId = "use-custom-shader";
        const string ShaderAssetIdFieldId = "shader-asset-id";
        const string TextureIdFieldId = "texture-id";
        const string RoughnessFieldId = "roughness";
        const string MetallicFieldId = "metallic";
        const string SpecularFieldId = "specular";
        const string BaseColorFieldId = "base-color";
        const string CastsShadowFieldId = "casts-shadow";
        const string Ps2CastShadowsFieldId = "cast-shadows";
        const string ReceivesShadowFieldId = "receives-shadow";
        const string AlphaModeFieldId = "alpha-mode";
        const string DoubleSidedFieldId = "double-sided";
        const string VertexColorModeFieldId = "vertex-color-mode";
        const string LightingModeFieldId = "lighting-mode";

        /// <summary>Opaque authored colors shared by every platform in stable M/R row-major order.</summary>
        static readonly string[] GalleryBaseColors = new[] {
            "#DB4242FF", "#42DB6FFF", "#9B42DBFF", "#DBC842FF", "#42C2DBFF",
            "#DB4295FF", "#68DB42FF", "#4842DBFF", "#DB7542FF", "#42DBA2FF",
            "#CF42DBFF", "#BBDB42FF", "#428EDBFF", "#DB4262FF", "#42DB4FFF",
            "#7C42DBFF", "#DBA842FF", "#42DBD5FF", "#DB42B5FF", "#88DB42FF",
            "#425BDBFF", "#DB5542FF", "#42DB82FF", "#AF42DBFF", "#DBDB42FF"
        };

        /// <summary>
        /// Relative project folder used for the generated PBR gallery materials.
        /// </summary>
        const string MaterialRootRelativePath = "materials/rendering/pbr_gallery";

        /// <summary>
        /// Service used to persist generated authored material assets plus their per-platform material settings.
        /// </summary>
        readonly IEditorProjectAuthoringSession AuthoringSession;
        readonly EditorAuthoringTransaction Transaction;
        readonly GeneratedMaterialAssetWriteService MaterialWriteService;

        /// <summary>
        /// Initializes one PBR material gallery material factory.
        /// </summary>
        public PbrMaterialGalleryMaterialFactory(IEditorProjectAuthoringSession authoringSession, EditorAuthoringTransaction transaction) {
            AuthoringSession = authoringSession ?? throw new ArgumentNullException(nameof(authoringSession));
            Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
            MaterialWriteService = new GeneratedMaterialAssetWriteService(AuthoringSession, transaction);
        }

        /// <summary>
        /// Resolves the flat gallery index for a metallic/roughness step pair, in row-major (metallic, then roughness) order.
        /// </summary>
        /// <param name="metallicIndex">Zero-based metallic step index.</param>
        /// <param name="roughnessIndex">Zero-based roughness step index.</param>
        /// <returns>Flat index into the twenty-five element gallery material array.</returns>
        public static int ResolveIndex(int metallicIndex, int roughnessIndex) {
            if (metallicIndex < 0 || metallicIndex >= MetallicSteps) {
                throw new ArgumentOutOfRangeException(nameof(metallicIndex));
            } else if (roughnessIndex < 0 || roughnessIndex >= RoughnessSteps) {
                throw new ArgumentOutOfRangeException(nameof(roughnessIndex));
            }

            return (metallicIndex * RoughnessSteps) + roughnessIndex;
        }

        /// <summary>
        /// Resolves the authored metallic value for a metallic step index, evenly spanning zero to one.
        /// </summary>
        /// <param name="metallicIndex">Zero-based metallic step index.</param>
        /// <returns>Authored metallic scalar.</returns>
        public static float ResolveMetallic(int metallicIndex) {
            return metallicIndex / (float)(MetallicSteps - 1);
        }

        /// <summary>
        /// Resolves the authored roughness value for a roughness step index, evenly spanning zero to one.
        /// </summary>
        /// <param name="roughnessIndex">Zero-based roughness step index.</param>
        /// <returns>Authored roughness scalar.</returns>
        public static float ResolveRoughness(int roughnessIndex) {
            return roughnessIndex / (float)(RoughnessSteps - 1);
        }

        /// <summary>
        /// Writes the twenty-five file-backed material assets and settings documents used by the gallery scene.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative city project root path.</param>
        public void WriteMaterialAssets(string projectRootPath) {
            if (string.IsNullOrWhiteSpace(projectRootPath)) {
                throw new ArgumentException("Project root path must be provided.", nameof(projectRootPath));
            }

            XboxSimpleLitMaterialAuthoring.WriteShader(AuthoringSession, Transaction, projectRootPath, false);

            for (int metallicIndex = 0; metallicIndex < MetallicSteps; metallicIndex++) {
                for (int roughnessIndex = 0; roughnessIndex < RoughnessSteps; roughnessIndex++) {
                    WriteMaterialAsset(projectRootPath, metallicIndex, roughnessIndex);
                }
            }
        }

        /// <summary>
        /// Creates the twenty-five runtime materials used while authoring the gallery scene.
        /// </summary>
        /// <returns>Runtime materials ordered by <see cref="ResolveIndex"/>.</returns>
        public RuntimeMaterial[] CreateRuntimeMaterials() {
            RuntimeMaterial[] materials = new RuntimeMaterial[MetallicSteps * RoughnessSteps];
            for (int metallicIndex = 0; metallicIndex < MetallicSteps; metallicIndex++) {
                for (int roughnessIndex = 0; roughnessIndex < RoughnessSteps; roughnessIndex++) {
                    materials[ResolveIndex(metallicIndex, roughnessIndex)] = CreateRuntimeMaterial(metallicIndex, roughnessIndex);
                }
            }

            return materials;
        }

        /// <summary>
        /// Creates one runtime material for the supplied metallic/roughness step pair using the generated standard shader path.
        /// </summary>
        /// <param name="metallicIndex">Zero-based metallic step index.</param>
        /// <param name="roughnessIndex">Zero-based roughness step index.</param>
        /// <returns>Runtime material instance for the supplied step pair.</returns>
        RuntimeMaterial CreateRuntimeMaterial(int metallicIndex, int roughnessIndex) {
            ShaderMaterialAsset materialAsset = new ShaderMaterialAsset {
                Id = CreateMaterialAssetId(metallicIndex, roughnessIndex),
                ShaderAssetId = StandardShaderAssetId,
                VertexProgram = StandardVertexProgramName,
                PixelProgram = StandardPixelProgramName,
                Variant = StandardMeshVariantName,
                RenderState = new MaterialRenderState(),
                CastsShadows = true,
                ReceivesShadows = true
            };
            ShaderAsset shaderAsset = AuthoringSession.LoadBuiltInShaderAsset(StandardShaderSourceFileName);
            materialAsset.ConstantBuffers = CreateMaterialConstantBuffers(metallicIndex, roughnessIndex, ResolveBaseColor(metallicIndex, roughnessIndex));

            RuntimeMaterial runtimeMaterial = AuthoringSession.OwningCore.RenderManager3D.BuildMaterialFromRaw(materialAsset, shaderAsset);
            StandardMaterialTextureBindingDefaults.Apply(ShaderRuntimeMaterialAccess.Require(runtimeMaterial), AuthoringSession.OwningCore.RenderManager2D);
            return runtimeMaterial;
        }

        /// <summary>
        /// Writes one file-backed material asset and its settings document for the supplied step pair.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative city project root path.</param>
        /// <param name="metallicIndex">Zero-based metallic step index.</param>
        /// <param name="roughnessIndex">Zero-based roughness step index.</param>
        void WriteMaterialAsset(string projectRootPath, int metallicIndex, int roughnessIndex) {
            string relativePath = BuildMaterialRelativePath(metallicIndex, roughnessIndex);
            MaterialWriteService.WriteMaterial(relativePath, CreateGeneratedMaterialDefinition(metallicIndex, roughnessIndex));
        }

        /// <summary>
        /// Creates one generated authored material definition for the supplied step pair.
        /// </summary>
        /// <param name="metallicIndex">Zero-based metallic step index.</param>
        /// <param name="roughnessIndex">Zero-based roughness step index.</param>
        /// <returns>Generated authored material definition populated for every supported platform.</returns>
        GeneratedMaterialAssetDefinition CreateGeneratedMaterialDefinition(int metallicIndex, int roughnessIndex) {
            float metallic = ResolveMetallic(metallicIndex);
            float roughness = ResolveRoughness(roughnessIndex);
            string metallicText = metallic.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            string roughnessText = roughness.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            string baseColor = ResolveBaseColor(metallicIndex, roughnessIndex);

            GeneratedMaterialAssetDefinition definition = new GeneratedMaterialAssetDefinition();
            definition.MaterialAsset = new ShaderMaterialAsset {
                Id = CreateMaterialAssetId(metallicIndex, roughnessIndex),
                ConstantBuffers = CreateMaterialConstantBuffers(metallicIndex, roughnessIndex, baseColor),
                RenderState = new MaterialRenderState(),
                CastsShadows = true,
                ReceivesShadows = true
            };

            GeneratedMaterialPlatformDefinition windowsSettings = definition.GetOrCreatePlatform("windows");
            windowsSettings.SchemaId = WindowsMaterialSchemaId;
            windowsSettings.SetFieldValue(UseCustomShaderFieldId, "false");
            windowsSettings.SetFieldValue(ShaderAssetIdFieldId, StandardShaderAssetId);
            windowsSettings.SetFieldValue(TextureIdFieldId, string.Empty);
            windowsSettings.SetFieldValue(MetallicFieldId, metallicText);
            windowsSettings.SetFieldValue(RoughnessFieldId, roughnessText);
            windowsSettings.SetFieldValue(SpecularFieldId, "0.5");
            windowsSettings.SetFieldValue(AlphaModeFieldId, "opaque");
            windowsSettings.SetFieldValue(DoubleSidedFieldId, "false");
            windowsSettings.SetFieldValue(CastsShadowFieldId, "true");
            windowsSettings.SetFieldValue(ReceivesShadowFieldId, "true");
            windowsSettings.SetFieldValue(BaseColorFieldId, baseColor);

            GeneratedMaterialPlatformDefinition ps3Settings = definition.GetOrCreatePlatform("ps3");
            ps3Settings.SchemaId = "ps3-standard-v1";
            ps3Settings.SetFieldValue(BaseColorFieldId, baseColor);
            ps3Settings.SetFieldValue(MetallicFieldId, metallicText);
            ps3Settings.SetFieldValue(RoughnessFieldId, roughnessText);
            ps3Settings.SetFieldValue(SpecularFieldId, "0.5");
            ps3Settings.SetFieldValue(DoubleSidedFieldId, "false");
            ps3Settings.SetFieldValue(VertexColorModeFieldId, "ignore");
            ps3Settings.SetFieldValue(LightingModeFieldId, "lit");
            ps3Settings.SetFieldValue(CastsShadowFieldId, "true");
            ps3Settings.SetFieldValue(ReceivesShadowFieldId, "true");

            GeneratedMaterialPlatformDefinition webgpuSettings = definition.GetOrCreatePlatform("webgpu");
            webgpuSettings.SchemaId = WindowsMaterialSchemaId;
            webgpuSettings.SetFieldValue(UseCustomShaderFieldId, "false");
            webgpuSettings.SetFieldValue(ShaderAssetIdFieldId, StandardShaderAssetId);
            webgpuSettings.SetFieldValue(TextureIdFieldId, string.Empty);
            webgpuSettings.SetFieldValue(MetallicFieldId, metallicText);
            webgpuSettings.SetFieldValue(RoughnessFieldId, roughnessText);
            webgpuSettings.SetFieldValue(SpecularFieldId, "0.5");
            webgpuSettings.SetFieldValue(AlphaModeFieldId, "opaque");
            webgpuSettings.SetFieldValue(DoubleSidedFieldId, "false");
            webgpuSettings.SetFieldValue(CastsShadowFieldId, "true");
            webgpuSettings.SetFieldValue(ReceivesShadowFieldId, "true");
            webgpuSettings.SetFieldValue(BaseColorFieldId, baseColor);

            GeneratedMaterialPlatformDefinition pspSettings = definition.GetOrCreatePlatform("psp");
            pspSettings.SchemaId = WindowsMaterialSchemaId;
            pspSettings.SetFieldValue(UseCustomShaderFieldId, "false");
            pspSettings.SetFieldValue(ShaderAssetIdFieldId, StandardShaderAssetId);
            pspSettings.SetFieldValue(TextureIdFieldId, string.Empty);
            pspSettings.SetFieldValue(MetallicFieldId, metallicText);
            pspSettings.SetFieldValue(RoughnessFieldId, roughnessText);
            pspSettings.SetFieldValue(SpecularFieldId, "0.5");
            pspSettings.SetFieldValue(AlphaModeFieldId, "opaque");
            pspSettings.SetFieldValue(DoubleSidedFieldId, "false");
            pspSettings.SetFieldValue(CastsShadowFieldId, "true");
            pspSettings.SetFieldValue(ReceivesShadowFieldId, "true");
            pspSettings.SetFieldValue(BaseColorFieldId, baseColor);

            GeneratedMaterialPlatformDefinition vitaSettings = definition.GetOrCreatePlatform("psvita");
            vitaSettings.SchemaId = WindowsMaterialSchemaId;
            vitaSettings.SetFieldValue(BaseColorFieldId, baseColor);
            vitaSettings.SetFieldValue(MetallicFieldId, metallicText);
            vitaSettings.SetFieldValue(RoughnessFieldId, roughnessText);
            vitaSettings.SetFieldValue(SpecularFieldId, "0.5");
            vitaSettings.SetFieldValue("parameter-contract", "2");

            // Keep all twenty-five objects and their authored PBR pairs. PS1 omits runtime
            // lighting so the low-poly gallery uses the flat packet pool instead of exhausting G3.
            GeneratedMaterialPlatformDefinition ps1Settings = definition.GetOrCreatePlatform("ps1");
            ps1Settings.SchemaId = Ps1MaterialSchemaId;
            ps1Settings.SetFieldValue(LightingModeFieldId, "vertex-lit");
            ps1Settings.SetFieldValue(AlphaModeFieldId, "opaque");
            ps1Settings.SetFieldValue(DoubleSidedFieldId, "false");
            ps1Settings.SetFieldValue(BaseColorFieldId, baseColor);

            GeneratedMaterialPlatformDefinition ps2Settings = definition.GetOrCreatePlatform("ps2");
            ps2Settings.SchemaId = Ps2MaterialSchemaId;
            ps2Settings.SetFieldValue(AlphaModeFieldId, "opaque");
            ps2Settings.SetFieldValue(DoubleSidedFieldId, "false");
            ps2Settings.SetFieldValue(Ps2CastShadowsFieldId, "true");
            ps2Settings.SetFieldValue(VertexColorModeFieldId, "ignore");
            ps2Settings.SetFieldValue(BaseColorFieldId, baseColor);

            // Tiny3D retains the authored base color without claiming a metallic/roughness workflow.
            GeneratedMaterialPlatformDefinition n64Settings = definition.GetOrCreatePlatform("n64");
            n64Settings.SchemaId = "n64-standard-v1";
            n64Settings.SetFieldValue(BaseColorFieldId, baseColor);
            n64Settings.SetFieldValue(LightingModeFieldId, "lit");
            n64Settings.SetFieldValue("transparency", "opaque");

            GeneratedMaterialPlatformDefinition gameCubeSettings = definition.GetOrCreatePlatform("gamecube");
            gameCubeSettings.SchemaId = GameCubeMaterialSchemaId;
            gameCubeSettings.SetFieldValue(DoubleSidedFieldId, "false");
            gameCubeSettings.SetFieldValue(VertexColorModeFieldId, "ignore");
            gameCubeSettings.SetFieldValue(BaseColorFieldId, baseColor);
            gameCubeSettings.SetFieldValue(LightingModeFieldId, "lit");

            GeneratedMaterialPlatformDefinition dsSettings = definition.GetOrCreatePlatform("ds");
            dsSettings.SchemaId = DsMaterialSchemaId;
            dsSettings.SetFieldValue(DoubleSidedFieldId, "false");
            dsSettings.SetFieldValue(VertexColorModeFieldId, "ignore");
            dsSettings.SetFieldValue(BaseColorFieldId, baseColor);
            dsSettings.SetFieldValue(LightingModeFieldId, "lit");

            XboxSimpleLitMaterialAuthoring.Configure(definition.GetOrCreatePlatform("xbox"), false, string.Empty, baseColor);
            ConfigurePlatformColor(definition, "x360", "x360-opaque-unlit", baseColor);
            ConfigurePlatformColor(definition, "wii", "wii-standard-textured", baseColor);
            ConfigurePlatformColor(definition, "wiiu", "wiiu-standard-textured", baseColor);
            ConfigurePlatformColor(definition, "3ds", "3ds-standard-textured", baseColor);
            ConfigurePlatformColor(definition, "dc", "dc-standard-v1", baseColor);
            return definition;
        }

        /// <summary>Sets the authored color without changing a backend's existing default material family.</summary>
        static void ConfigurePlatformColor(GeneratedMaterialAssetDefinition definition, string platformId, string schemaId, string baseColor) {
            GeneratedMaterialPlatformDefinition settings = definition.GetOrCreatePlatform(platformId);
            settings.SchemaId = schemaId;
            settings.SetFieldValue(BaseColorFieldId, baseColor);
        }

        /// <summary>Resolves the same authored color for preview, cooked and native material paths.</summary>
        static string ResolveBaseColor(int metallicIndex, int roughnessIndex) {
            return GalleryBaseColors[ResolveIndex(metallicIndex, roughnessIndex)];
        }

        /// <summary>Preserves the complete common material data for platforms that inherit it.</summary>
        static MaterialConstantBufferAsset[] CreateMaterialConstantBuffers(int metallicIndex, int roughnessIndex, string baseColor) {
            return new[] {
                new MaterialConstantBufferAsset {
                    Name = StandardMaterialBaseColorDefaults.BaseColorBufferName,
                    Data = StandardMaterialBaseColorDefaults.CreateConstantBufferData(ParseColor(baseColor))
                },
                new MaterialConstantBufferAsset {
                    Name = StandardMaterialMetallicDefaults.MetallicBufferName,
                    Data = StandardMaterialMetallicDefaults.CreateConstantBufferData(ResolveMetallic(metallicIndex))
                },
                new MaterialConstantBufferAsset {
                    Name = StandardMaterialRoughnessDefaults.RoughnessBufferName,
                    Data = StandardMaterialRoughnessDefaults.CreateConstantBufferData(ResolveRoughness(roughnessIndex))
                },
                new MaterialConstantBufferAsset {
                    Name = StandardMaterialSpecularDefaults.SpecularBufferName,
                    Data = StandardMaterialSpecularDefaults.CreateConstantBufferData(0.5f)
                }
            };
        }

        /// <summary>
        /// Builds the stable per-material relative path used by the supplied step pair.
        /// </summary>
        /// <param name="metallicIndex">Zero-based metallic step index.</param>
        /// <param name="roughnessIndex">Zero-based roughness step index.</param>
        /// <returns>Stable project-relative material path.</returns>
        static string BuildMaterialRelativePath(int metallicIndex, int roughnessIndex) {
            return MaterialRootRelativePath + "/M" + metallicIndex + "R" + roughnessIndex + ".hasset";
        }

        /// <summary>
        /// Creates one stable material asset id for the supplied step pair.
        /// </summary>
        /// <param name="metallicIndex">Zero-based metallic step index.</param>
        /// <param name="roughnessIndex">Zero-based roughness step index.</param>
        /// <returns>Material asset id stored inside the serialized file-backed asset.</returns>
        static string CreateMaterialAssetId(int metallicIndex, int roughnessIndex) {
            return "Materials.rendering.pbr_gallery.M" + metallicIndex + "R" + roughnessIndex;
        }

        /// <summary>
        /// Parses one authored hex color string into a normalized float4 color.
        /// </summary>
        /// <param name="colorValue">Authored color string in <c>#RRGGBBAA</c> form.</param>
        /// <returns>Normalized float4 color.</returns>
        static float4 ParseColor(string colorValue) {
            uint rgba = Convert.ToUInt32(colorValue.Substring(1, 8), 16);
            return new float4(
                ((rgba >> 24) & 0xFF) / 255f,
                ((rgba >> 16) & 0xFF) / 255f,
                ((rgba >> 8) & 0xFF) / 255f,
                (rgba & 0xFF) / 255f);
        }
    }
}
