using DemoDisc.EditorTools;
using helengine.editor;

namespace DemoDisc.EditorTools.tests;
public sealed class Ps3GalleryAuthoringTests {
    [Fact]
    public void PublicAuthoringPersistsTwentyFivePs3PbrPairsWithWindowsBaseColor() {
        string root=Path.Combine(Environment.GetEnvironmentVariable("HELENGINE_TEST_TEMP_ROOT")
            ??Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")),"ps3-gallery");
        using var graph=new RenderingTestGeneratedAssetGraph(root);
        var session=graph.CreateAuthoringSession(root);
        using(var tx=session.BeginTransaction()) {
            new PbrMaterialGalleryMaterialFactory(session,tx).WriteMaterialAssets(root);
            tx.Commit();
        }
        using var read=session.BeginTransaction();
        var pairs=new HashSet<string>();
        for(int m=0;m<5;m++)for(int r=0;r<5;r++) {
            string path=$"materials/rendering/pbr_gallery/M{m}R{r}.hasset";
            var ps3=session.LoadMaterialPlatformSettings(path,"ps3",read);
            var windows=session.LoadMaterialPlatformSettings(path,"windows",read);
            Assert.Equal("ps3-standard-v1",ps3.SchemaId);
            foreach(string key in new[]{"base-color","roughness","metallic","specular","casts-shadow","receives-shadow","double-sided"})
                Assert.Equal(windows.FieldValues[key],ps3.FieldValues[key]);
            Assert.Equal("#B0B0B0FF",ps3.FieldValues["base-color"]);
            Assert.Equal("lit",ps3.FieldValues["lighting-mode"]);
            pairs.Add(ps3.FieldValues["metallic"]+"/"+ps3.FieldValues["roughness"]);
        }
        Assert.Equal(25,pairs.Count);
    }
}
