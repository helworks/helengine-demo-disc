using helengine;
using helengine.editor;

namespace DemoDisc.EditorTools {
    /// <summary>Applies the qualified Dreamcast sphere render tessellation without changing Physics bodies or collider payloads.</summary>
    public static class PhysicsDreamcastSphereAuthoring {
        /// <summary>Adds only a Dreamcast mesh modifier to sphere entities in one explicitly selected curated scene.</summary>
        /// <param name="children">Curated scene children whose base component records remain unchanged.</param>
        public static void Apply(IReadOnlyList<SceneEntityAsset> children) {
            if (children == null) {
                throw new ArgumentNullException(nameof(children));
            }
            for (int index = 0; index < children.Count; index++) {
                SceneEntityAsset entity = children[index];
                if (entity == null) {
                    throw new ArgumentException("Scene children cannot contain null entities.", nameof(children));
                }
                if (!entity.Components.Any(component => component.ComponentTypeId == "helengine.SphereCollider3DComponent")) {
                    continue;
                }
                for (int componentIndex = 0; componentIndex < entity.Components.Length; componentIndex++) {
                    SceneComponentAssetRecord component = entity.Components[componentIndex];
                    if (component.ComponentTypeId == "helengine.MeshComponent") {
                        EntityComponentSaveState state = new EntityComponentSaveState();
                        MeshComponentModifier reduction = new MeshComponentModifier(MeshComponentModifier.ReduceKind) {
                            ReductionEnabled = true,
                            MaximumVertices = 64,
                            MaximumIndices = 384,
                            SphereRings = 6,
                            SphereSectors = 8
                        };
                        new MeshComponentModifierStackService().SetStack(state, EditorOverrideScope.ForPlatform("dc"), new[] { reduction });
                        entity.Components[componentIndex] = new ComponentPlatformOverridePayloadService().Wrap(component, state);
                    }
                }
            }
        }
    }
}
