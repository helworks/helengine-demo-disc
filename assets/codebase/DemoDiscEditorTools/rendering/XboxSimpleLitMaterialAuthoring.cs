using helengine;
namespace DemoDisc.EditorTools {
    /// <summary>Xbox-only CPU directional Lambert contract; no metallic/roughness or shadow evaluation.</summary>
    public static class XboxSimpleLitMaterialAuthoring {
        public static void Configure(GeneratedMaterialPlatformDefinition platform, bool textured, string textureId, string baseColor) {
            string id = "shaders.rendering.XboxSimpleLit" + (textured ? "Textured" : "Color");
            platform.SchemaId = "standard-shader";
            platform.SetFieldValue("use-custom-shader", "true");
            platform.SetFieldValue("shader-asset-id", id);
            platform.SetFieldValue("vertex-program", id + ".vs");
            platform.SetFieldValue("pixel-program", id + ".ps");
            platform.SetFieldValue("variant", "default");
            platform.SetFieldValue("texture-id", textured ? textureId : string.Empty);
            platform.SetFieldValue("base-color", baseColor);
            platform.SetFieldValue("alpha-mode", "opaque");
            platform.SetFieldValue("double-sided", "false");
        }
        /// <summary>Publish exact shader bytes atomically with generated materials through the owning transaction.</summary>
        public static void WriteShader(IEditorProjectAuthoringSession session, EditorAuthoringTransaction transaction, string projectRoot, bool textured) {
            string name = "XboxSimpleLit" + (textured ? "Textured" : "Color");
            string relative = "assets/shaders/rendering/" + name + ".hlsl";
            string path = Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            string prior = File.Exists(path) ? "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant() : string.Empty;
            string source = (textured ? TexturedSource : ColorSource).Replace("\r\n", "\n").TrimEnd('\r', '\n') + "\n";
            session.WriteGeneratedFile(relative, System.Text.Encoding.UTF8.GetBytes(source), prior, EditorGeneratedFileKind.Source, transaction);
        }
        const string ColorSource = """
            cbuffer TransformBuffer : register(b0) { row_major float4x4 worldViewProj; };
            cbuffer BaseColorBuffer : register(b1) { float4 baseColor; };
            struct VertexInput { float3 position : POSITION; float4 lighting : COLOR0; };
            struct VertexOutput { float4 position : SV_POSITION; float4 color : COLOR0; };
            VertexOutput VS(VertexInput input) {
                VertexOutput output;
                output.position = mul(float4(input.position, 1.0f), worldViewProj);
                output.color = input.lighting * baseColor;
                return output;
            }
            float4 PS(VertexOutput input) : SV_TARGET { return input.color; }
            """;
        const string TexturedSource = """
            cbuffer TransformBuffer : register(b0) { row_major float4x4 worldViewProj; };
            cbuffer BaseColorBuffer : register(b1) { float4 baseColor; };
            Texture2D DiffuseTexture : register(t0);
            SamplerState DiffuseTextureSampler : register(s0);
            struct VertexInput { float3 position : POSITION; float4 lighting : COLOR0; float2 uv : TEXCOORD0; };
            struct VertexOutput { float4 position : SV_POSITION; float4 color : COLOR0; float2 uv : TEXCOORD0; };
            VertexOutput VS(VertexInput input) {
                VertexOutput output;
                output.position = mul(float4(input.position, 1.0f), worldViewProj);
                output.color = input.lighting * baseColor;
                output.uv = input.uv;
                return output;
            }
            float4 PS(VertexOutput input) : SV_TARGET {
                return DiffuseTexture.Sample(DiffuseTextureSampler, input.uv) * input.color;
            }
            """;
    }
}
