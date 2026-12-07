using System.Reflection;
using DemoDisc.EditorTools;
using helengine;
using helengine.editor;
using Definition = DemoDisc.EditorTools.GeneratedMaterialAssetDefinition;
using Writer = DemoDisc.EditorTools.GeneratedMaterialAssetWriteService;
namespace DemoDisc.EditorTools.tests {
    /// <summary>Regresses the two Showcase albedos through real authoring, stale overrides and import sidecars.</summary>
    public sealed class N64ShowcaseMaterialTests {
        static string Root(string name) => Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT") ?? throw new InvalidOperationException("Set test root"), name);
        static readonly string[] Materials = {PbrTexturedShowcaseMaterialFactory.MetalMaterialRelativePath, PbrTexturedShowcaseMaterialFactory.WoodMaterialRelativePath};
        static readonly string[] Ids = {PbrTexturedShowcaseMaterialFactory.MetalMaterialAssetId, PbrTexturedShowcaseMaterialFactory.WoodMaterialAssetId};
        static readonly string[] Albedos = {PbrTexturedShowcaseMaterialFactory.MetalDiffuseTextureRelativePath, PbrTexturedShowcaseMaterialFactory.WoodDiffuseTextureRelativePath};
        static readonly string[] Roughness = {PbrTexturedShowcaseMaterialFactory.MetalRoughnessTextureRelativePath, PbrTexturedShowcaseMaterialFactory.WoodRoughnessTextureRelativePath};
        static Definition Define(PbrTexturedShowcaseMaterialFactory factory, int index, string diffuse) => (Definition)typeof(PbrTexturedShowcaseMaterialFactory).GetMethod("CreateDefinition", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(factory, new object[] {Ids[index], diffuse, "00000000-0000-0000-0000-000000000003", index==0?"1.0":"0.0"})!;
        static void CopySources(string root) {
            string original=Environment.GetEnvironmentVariable("HELENGINE_TEST_PROJECT_ROOT") ?? throw new InvalidOperationException("Set source project");
            foreach(string path in Albedos.Concat(Roughness)) {
                string target=Path.Combine(root,"assets",path.Replace('/',Path.DirectorySeparatorChar));Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(original,"assets",path.Replace('/',Path.DirectorySeparatorChar)),target,true);
            }
        }
        static TextureAssetImportSettings ReadImport(string root,string path) {using var input=File.OpenRead(Path.Combine(root,"assets",path.Replace('/',Path.DirectorySeparatorChar))+".hasset");return TextureAssetImportSettingsBinarySerializer.Deserialize(input);}

        [Fact]
        public void DefinitionsDeclareN64AlbedoIdsAndRetainOtherPlatformIntent() {
            string root=Root("definitions");using var graph=new RenderingTestGeneratedAssetGraph(root);var session=graph.CreateAuthoringSession(root);using var tx=session.BeginTransaction();var factory=new PbrTexturedShowcaseMaterialFactory(session,tx);
            for(int index=0;index<2;index++) {
                string diffuse="00000000-0000-0000-0000-00000000000"+(index+1);var definition=Define(factory,index,diffuse);
                Assert.True(definition.Platforms.ContainsKey("n64"),"Showcase must replace legacy empty N64 overrides with the authored albedo ID.");
                var target=definition.Platforms["n64"];Assert.Equal("n64-standard-v1",target.SchemaId);Assert.Equal(diffuse,target.FieldValues["texture-id"]);Assert.Equal("lit",target.FieldValues["lighting-mode"]);Assert.Equal("opaque",target.FieldValues["transparency"]);
                Assert.Equal(diffuse,definition.Platforms["dc"].FieldValues["texture-id"]);Assert.Equal("dc-standard-v1",definition.Platforms["dc"].SchemaId);
                Assert.Equal(diffuse,definition.Platforms["ps2"].FieldValues["texture-id"]);Assert.Equal(diffuse,definition.Platforms["windows"].FieldValues["texture-id"]);
            }
        }

        [Fact]
        public void PublicGenerationReplacesLegacyEmptyN64MaterialOverrides() {
            string root=Root("legacy-empty-overrides");CopySources(root);using var graph=new RenderingTestGeneratedAssetGraph(root);var session=graph.CreateAuthoringSession(root);
            using(var tx=session.BeginTransaction()) {
                var factory=new PbrTexturedShowcaseMaterialFactory(session,tx);var writer=new Writer(session,tx);
                for(int index=0;index<2;index++) {var definition=Define(factory,index,"00000000-0000-0000-0000-00000000000"+(index+1));var legacy=definition.GetOrCreatePlatform("n64");legacy.SchemaId="n64-standard-v1";legacy.SetFieldValue("texture-id",string.Empty);legacy.SetFieldValue("texture-relative-path",string.Empty);writer.WriteMaterial(Materials[index],definition);}tx.Commit();
            }
            using(var tx=session.BeginTransaction()) {new PbrTexturedShowcaseMaterialFactory(session,tx).WriteMaterialAssets(root,session);tx.Commit();}
            using var read=session.BeginTransaction();
            for(int index=0;index<2;index++) {var common=session.LoadMaterialAsset(Materials[index],"windows",read);Assert.False(string.IsNullOrWhiteSpace(common.DiffuseTextureAssetId));var material=session.LoadMaterialAsset(Materials[index],"n64",read);Assert.Equal(common.DiffuseTextureAssetId,material.DiffuseTextureAssetId);}
        }

        [Fact]
        public void OnlyAlbedosPersistN64Ci4AndKeepOtherPlatformImportSettings() {
            string root=Root("import-intent");CopySources(root);
            foreach(string path in Albedos.Concat(Roughness)) {
                var before=new TextureAssetImportSettings();before.Importer.ImporterId="gdi";before.Processor.Platforms["ps2"]=new TextureAssetProcessorSettings{MaxResolution=256,ColorFormat=TextureAssetColorFormat.Indexed8,AlphaPrecision=TextureAssetAlphaPrecision.A8};
                before.Processor.Platforms["dc"]=new TextureAssetProcessorSettings{MaxResolution=512,ColorFormat=TextureAssetColorFormat.Rgba32,AlphaPrecision=TextureAssetAlphaPrecision.A8};
                using var output=File.Create(Path.Combine(root,"assets",path.Replace('/',Path.DirectorySeparatorChar))+".hasset");TextureAssetImportSettingsBinarySerializer.Serialize(output,before);
            }
            using var graph=new RenderingTestGeneratedAssetGraph(root);var session=graph.CreateAuthoringSession(root);
            using(var tx=session.BeginTransaction()) {new PbrTexturedShowcaseMaterialFactory(session,tx).WriteMaterialAssets(root,session);tx.Commit();}
            foreach(string path in Albedos) {
                var settings=ReadImport(root,path);Assert.True(settings.Processor.Platforms.ContainsKey("n64"),"Albedo importer must persist bounded N64 CI4 intent.");var target=settings.Processor.Platforms["n64"];
                Assert.Equal(64,target.MaxResolution);Assert.Equal(TextureAssetColorFormat.Indexed4,target.ColorFormat);Assert.Equal(TextureAssetAlphaPrecision.A8,target.AlphaPrecision);Assert.Equal(TextureAssetIndexingMethod.QuantizedIndexed.ToString(),target.IndexingMethodId);
                Assert.Equal(256,settings.Processor.Platforms["ps2"].MaxResolution);Assert.Equal(TextureAssetColorFormat.Indexed8,settings.Processor.Platforms["ps2"].ColorFormat);
            }
            foreach(string path in Roughness) Assert.False(ReadImport(root,path).Processor.Platforms.ContainsKey("n64"));
            foreach(string path in Albedos.Concat(Roughness)) {
                var settings=ReadImport(root,path);
                Assert.Equal(256,settings.Processor.Platforms["ps2"].MaxResolution);Assert.Equal(TextureAssetColorFormat.Indexed8,settings.Processor.Platforms["ps2"].ColorFormat);Assert.Equal(TextureAssetAlphaPrecision.A8,settings.Processor.Platforms["ps2"].AlphaPrecision);
                Assert.Equal(512,settings.Processor.Platforms["dc"].MaxResolution);Assert.Equal(TextureAssetColorFormat.Rgba32,settings.Processor.Platforms["dc"].ColorFormat);Assert.Equal(TextureAssetAlphaPrecision.A8,settings.Processor.Platforms["dc"].AlphaPrecision);
            }
        }
    }
}
