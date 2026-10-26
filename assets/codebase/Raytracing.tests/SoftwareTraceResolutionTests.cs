using System.Runtime.CompilerServices;
using helengine;
using DemoDisc.Raytracing;

namespace DemoDisc.Raytracing.tests {
    /// <summary>Preserves the established software image policy when native desktop and Apple targets are selected.</summary>
    public sealed class SoftwareTraceResolutionTests {
        /// <summary>Native target identifiers use the same explicit 320x240 accumulator as Windows.</summary>
        /// <param name="platform">Supported target identifier, including case variants.</param>
        [Theory]
        [InlineData("linux")]
        [InlineData("LINUX")]
        [InlineData("macos")]
        [InlineData("MACOS")]
        [InlineData("ios")]
        [InlineData("IOS")]
        [InlineData("windows")]
        [InlineData("ps3")]
        [InlineData("PS3")]
        [InlineData("PlayStation 3")]
        [InlineData("PLAYSTATION 3")]
        public void NativePlatformsUseExistingSoftwareImagePolicy(string platform) {
            SoftwareTraceResolution resolution=SoftwareTraceResolution.ForPlatform(platform);
            Assert.Equal(320,resolution.Width);
            Assert.Equal(240,resolution.Height);
            Assert.Equal(76800,resolution.PixelCount);
            Assert.Equal(76800L * Unsafe.SizeOf<float3>(),resolution.AccumulatorBytes);
        }

        /// <summary>The native Vita runtime name preserves the canonical platform resolution and accumulator budget.</summary>
        /// <param name="platform">Native platform name, including a case variant.</param>
        [Theory]
        [InlineData("PS Vita")]
        [InlineData("ps vita")]
        public void VitaRuntimeNameUsesCanonicalSoftwareImagePolicy(string platform) {
            SoftwareTraceResolution canonical=SoftwareTraceResolution.ForPlatform("psvita");
            SoftwareTraceResolution native=SoftwareTraceResolution.ForPlatform(platform);
            Assert.Equal(320,canonical.Width);
            Assert.Equal(240,canonical.Height);
            Assert.Equal(canonical.Width,native.Width);
            Assert.Equal(canonical.Height,native.Height);
            Assert.Equal(canonical.PixelCount,native.PixelCount);
            Assert.Equal(canonical.AccumulatorBytes,native.AccumulatorBytes);
        }

        /// <summary>Adding native targets does not weaken explicit failure for unknown platform identifiers.</summary>
        [Fact]
        public void UnknownPlatformsRemainRejected() {
            Assert.Throws<ArgumentOutOfRangeException>(()=>SoftwareTraceResolution.ForPlatform("unsupported-native"));
        }
    }
}