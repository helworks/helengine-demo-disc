using helengine;

namespace DemoDisc.Raytracing {
    /// <summary>
    /// Stores one authored software-path-tracer material description.
    /// </summary>
    public sealed class SoftwareMaterial {
        /// <summary>
        /// Gets or sets the diffuse color used by the software material.
        /// </summary>
        public float3 DiffuseColor { get; set; } = float3.One;

        /// <summary>
        /// Gets or sets the emissive color used by the software material.
        /// </summary>
        public float3 EmissionColor { get; set; } = float3.Zero;

        /// <summary>
        /// Gets or sets the scalar strength applied to the emissive color.
        /// </summary>
        public float EmissionStrength { get; set; }
    }

    /// <summary>
    /// Stores one authored software-path-tracer model reference and its material descriptions.
    /// </summary>
    public sealed class SoftwareModelComponent : Component {
        /// <summary>Owns the nested material values created for this component by scene deserialization.</summary>
        [NativeOwnedMember]
        SoftwareMaterial[] materials;

        /// <summary>Owns the optional nested scattering values created for this component.</summary>
        [NativeOwnedMember]
        SoftwareScatteringMaterial[] scattering;

        /// <summary>
        /// Gets or sets the authored model reference used by the software path tracer.
        /// </summary>
        [CpuReadableModelReference]
        public SceneAssetReference ModelReference { get; set; }

        /// <summary>
        /// Borrows the authored materials; assigning an array transfers ownership of its container and elements to this component.
        /// </summary>
        [NativeBorrowedReturn]
        public SoftwareMaterial[] Materials {
            get => materials ?? Array.Empty<SoftwareMaterial>();
            [param: NativeTakesOwnership]
            set {
                if (materials == value) {
                    return;
                }
                if (materials != Array.Empty<SoftwareMaterial>()) {
                    NativeOwnership.DeleteItemsAndRelease(ref materials);
                }
                materials = value;
            }
        }

        /// <summary>
        /// Borrows optional scattering overrides aligned with Materials. Assigning an array transfers ownership of its container and elements.
        /// An empty array keeps every material diffuse.
        /// This append-only component field preserves the original unframed nested SoftwareMaterial payload.
        /// </summary>
        [ScenePersistenceAppend(0)]
        [NativeBorrowedReturn]
        public SoftwareScatteringMaterial[] Scattering {
            get => scattering ?? Array.Empty<SoftwareScatteringMaterial>();
            [param: NativeTakesOwnership]
            set {
                if (scattering == value) {
                    return;
                }
                if (scattering != Array.Empty<SoftwareScatteringMaterial>()) {
                    NativeOwnership.DeleteItemsAndRelease(ref scattering);
                }
                scattering = value;
            }
        }

        /// <summary>Releases component-owned nested values while leaving the borrowed model reference untouched.</summary>
        public override void Dispose() {
            // Array.Empty is a borrowed static sentinel in the native runtime, not an owned allocation.
            if (materials != Array.Empty<SoftwareMaterial>()) {
                NativeOwnership.DeleteItemsAndRelease(ref materials);
            }
            if (scattering != Array.Empty<SoftwareScatteringMaterial>()) {
                NativeOwnership.DeleteItemsAndRelease(ref scattering);
            }
            base.Dispose();
        }
    }
}
